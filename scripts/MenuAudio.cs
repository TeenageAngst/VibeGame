using System;
using System.Threading.Tasks;
using Godot;

/// <summary>Music styles cycled by settings / M key / footer pad (§6).</summary>
public enum MusicStyle { Dnb, Gabba, Off }

/// <summary>
/// Synthesized audio for the Y2K menu, ported from the reference's WebAudio
/// graph (spec §7): master gain 0.9 -> compressor -> out; music gain
/// vol/100*0.62 with a dotted-eighth delay send (fb 0.34, LP 3200Hz, wet .5);
/// DnB at 174 BPM and Gabba at 185 BPM over Am-F-C-G; PS2-style SFX
/// (tick / forward / back / error / start). Everything is rendered to
/// AudioStreamWav on a background thread at boot; loops are sample-exact so
/// loop points never click.
/// </summary>
public partial class MenuAudio : Node
{
	public const int Rate = 44100;

	private AudioStreamPlayer _music = null!;
	private readonly AudioStreamPlayer[] _sfx = new AudioStreamPlayer[6];
	private readonly System.Collections.Generic.Dictionary<string, float[]> _sfxPcm = new();
	private float[] _dnbPcm = Array.Empty<float>();
	private float[] _gabbaPcm = Array.Empty<float>();

	private MusicStyle _style = MusicStyle.Off;
	// Owner request (Task 2 ruling): SFX and music default to silent on
	// launch - LinearToDb(0) mutes at -80 dB. The settings rows still raise
	// them; MenuDemo's own display fields are zero-touch.
	private int _musicVol = 0;
	private int _sfxVol = 0;
	private int _sfxCursor;
	private bool _ready;

	public MusicStyle Style => _style;

	public override void _Ready()
	{
		_music = new AudioStreamPlayer { Name = "Music" };
		AddChild(_music);
		for (int i = 0; i < _sfx.Length; i++)
		{
			_sfx[i] = new AudioStreamPlayer { Name = $"Sfx{i}" };
			AddChild(_sfx[i]);
		}
		// Push the (now silent, owner-requested) field volumes onto the
		// players: Play() never sets VolumeDb, so without this the SFX
		// players would sit at the 0 dB default and ignore _sfxVol = 0.
		ApplySfx();
	}

	/// <summary>Renders every SFX and both music loops off the main thread.</summary>
	public async Task PrebakeAsync()
	{
		try
		{
			await Task.Run(() =>
			{
				_sfxPcm["tick"] = RenderTick();
				_sfxPcm["forward"] = RenderForward();
				_sfxPcm["back"] = RenderBack();
				_sfxPcm["error"] = RenderError();
				_sfxPcm["start"] = RenderStart();
				_dnbPcm = RenderMusic(174f, dnb: true);
				_gabbaPcm = RenderMusic(185f, dnb: false);
			});
		}
		catch (Exception e)
		{
			GD.PrintErr("[MenuAudio] prebake failed: ", e);
		}
		// Godot has no sync context: the Task.Run continuation above runs on a
		// threadpool thread, and audio node calls are main-thread-only.
		Callable.From(() => { ApplyMusic(); _ready = true; }).CallDeferred();
	}

	public void SetMusicStyle(MusicStyle s)
	{
		if (_style == s) return;
		_style = s;
		ApplyMusic();
	}

	public void CycleMusicStyle() =>
		SetMusicStyle(_style switch { MusicStyle.Dnb => MusicStyle.Gabba, MusicStyle.Gabba => MusicStyle.Off, _ => MusicStyle.Dnb });

	public void SetMusicVolume(int v)
	{
		_musicVol = Mathf.Clamp(v, 0, 100);
		// Volume is a player property; no re-encode or restart needed.
		if (_music.Stream != null) _music.VolumeDb = LinearToDb(_musicVol / 100f * 0.62f);
	}
	public void SetSfxVolume(int v) { _sfxVol = Mathf.Clamp(v, 0, 105); ApplySfx(); }

	private void ApplyMusic()
	{
		if (!_ready) return;
		float[] pcm = _style switch { MusicStyle.Dnb => _dnbPcm, MusicStyle.Gabba => _gabbaPcm, _ => Array.Empty<float>() };
		if (pcm.Length == 0)
		{
			_music.Stop();
			return;
		}
		bool wasPlaying = _music.Playing;
		float pos = _music.GetPlaybackPosition();
		_music.Stream = ToWav(pcm, loop: true);
		_music.VolumeDb = LinearToDb(_musicVol / 100f * 0.62f);
		if (wasPlaying) _music.Play((float)(pos % (pcm.Length / (float)Rate)));
		else _music.Play();
	}

	private void ApplySfx()
	{
		float db = LinearToDb(_sfxVol / 100f);
		foreach (var p in _sfx) p.VolumeDb = db;
	}

	public void PlayTick() => Play("tick");
	public void PlayForward() => Play("forward");
	public void PlayBack() => Play("back");
	public void PlayError() => Play("error");
	public void PlayStart() => Play("start");

	/// <summary>Debug: dump rendered loops + SFX as 16-bit WAVs for offline
	/// verification (durations, peaks, loop-point discontinuity).</summary>
	public void ExportWavs(string dir)
	{
		System.IO.Directory.CreateDirectory(dir);
		foreach (var kv in _sfxPcm)
			System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"sfx_{kv.Key}.wav"), ToWavFile(kv.Value));
		if (_dnbPcm.Length > 0)
			System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "music_dnb.wav"), ToWavFile(_dnbPcm));
		if (_gabbaPcm.Length > 0)
			System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "music_gabba.wav"), ToWavFile(_gabbaPcm));
	}

	private void Play(string key)
	{
		if (!_ready || !_sfxPcm.TryGetValue(key, out var pcm)) return;
		var p = _sfx[_sfxCursor];
		_sfxCursor = (_sfxCursor + 1) % _sfx.Length;
		p.Stream = ToWav(pcm, loop: false);
		p.Play();
	}

	private static byte[] ToBytes(float[] pcm)
	{
		var bytes = new byte[pcm.Length * 2];
		for (int i = 0; i < pcm.Length; i++)
		{
			short s = (short)(Mathf.Clamp(pcm[i], -1f, 1f) * short.MaxValue);
			bytes[i * 2] = (byte)(s & 0xFF);
			bytes[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
		}
		return bytes;
	}

	/// <summary>RIFF/WAVE wrapper so exported files play in any player
	/// (ToBytes is the bare PCM payload for AudioStreamWav, no header).</summary>
	private static byte[] ToWavFile(float[] pcm)
	{
		var data = ToBytes(pcm);
		var b = new byte[44 + data.Length];
		void W(int off, string s) { for (int i = 0; i < s.Length; i++) b[off + i] = (byte)s[i]; }
		void W32(int off, int v)
		{
			b[off] = (byte)v; b[off + 1] = (byte)(v >> 8);
			b[off + 2] = (byte)(v >> 16); b[off + 3] = (byte)(v >> 24);
		}
		W(0, "RIFF"); W32(4, 36 + data.Length); W(8, "WAVE");
		W(12, "fmt "); W32(16, 16); W32(20, 1); // PCM
		W32(22, 1); // mono
		W32(24, Rate); W32(28, Rate * 2); // byte rate = rate * blockAlign
		W32(32, 2); W32(34, 16);
		W(36, "data"); W32(40, data.Length);
		Array.Copy(data, 0, b, 44, data.Length);
		return b;
	}

	private static AudioStreamWav ToWav(float[] pcm, bool loop)
	{
		var bytes = ToBytes(pcm);
		var wav = new AudioStreamWav
		{
			Data = bytes,
			MixRate = Rate,
			Format = AudioStreamWav.FormatEnum.Format16Bits,
			Stereo = false,
		};
		if (loop)
		{
			wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
			wav.LoopBegin = 0;
			// Godot forward-loop computes length as end-begin+1 (#119778);
			// -1 keeps the loop sample-exact instead of reading one frame past.
			wav.LoopEnd = Mathf.Max(0, pcm.Length - 1);
		}
		return wav;
	}

	private static float LinearToDb(float lin) => lin <= 0.0001f ? -80f : (float)(20.0 * Math.Log10(lin));

	// ------------------------------------------------------------ DSP basics

	private static float[] Silence(double secs) => new float[(int)(secs * Rate)];

	private static void AddMix(float[] dst, float[] src, int atSample)
	{
		for (int i = 0; i < src.Length && atSample + i < dst.Length; i++)
			dst[atSample + i] += src[i];
	}

	private static float Env(double t, double dur, double attack = 0.005, double release = 0.05)
	{
		if (t < attack) return (float)(t / attack);
		if (t > dur - release) return (float)Math.Max(0, (dur - t) / release);
		return 1f;
	}

	private static float Square(double t, double freq, float gain = 1f) =>
		(Math.Sin(Math.Tau * freq * t) >= 0 ? 1f : -1f) * gain;

	private static float Sine(double t, double freq, float gain = 1f) =>
		(float)Math.Sin(Math.Tau * freq * t) * gain;

	private static float Saw(double t, double freq, float gain = 1f)
	{
		double ph = freq * t;
		return (float)((ph - Math.Floor(ph)) * 2f - 1f) * gain;
	}

	private static float Noise(Random rng, float gain = 1f) => (float)((rng.NextDouble() * 2f - 1f) * gain);

	/// <summary>RBJ biquad; returns a stateful processor over a signal.</summary>
	private sealed class Biquad
	{
		private double _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;

		public void Bandpass(double freq, double q)
		{
			double w0 = Math.Tau * freq / Rate, alpha = Math.Sin(w0) / (2 * q);
			double b0 = alpha, b1 = 0, b2 = -alpha;
			double a0 = 1 + alpha, a1 = -2 * Math.Cos(w0), a2 = 1 - alpha;
			(_b0, _b1, _b2, _a1, _a2) = (b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
		}

		public void Lowpass(double freq, double q = 0.707)
		{
			double w0 = Math.Tau * freq / Rate, alpha = Math.Sin(w0) / (2 * q);
			double b0 = (1 - Math.Cos(w0)) / 2, b1 = 1 - Math.Cos(w0), b2 = (1 - Math.Cos(w0)) / 2;
			double a0 = 1 + alpha, a1 = -2 * Math.Cos(w0), a2 = 1 - alpha;
			(_b0, _b1, _b2, _a1, _a2) = (b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0);
		}

		public float Process(float x)
		{
			double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
			(_x2, _x1) = (_x1, x);
			(_y2, _y1) = (_y1, (float)y);
			return (float)y;
		}
	}

	/// <summary>Dotted-eighth feedback delay (time = 60/174*0.75s, fb .34,
	/// LP 3200Hz, wet .5) applied in-place to a rendered track (§7).</summary>
	private static void ApplyDelay(float[] buf, double bpm)
	{
		int delaySamples = (int)(60.0 / bpm * 0.75 * Rate);
		var lp = new Biquad();
		lp.Lowpass(3200);
		var wet = new float[buf.Length];
		for (int i = 0; i < buf.Length; i++)
		{
			float echo = i >= delaySamples ? wet[i - delaySamples] : 0f;
			float filtered = lp.Process(echo * 0.34f);
			wet[i] = buf[i] + filtered * 0.5f;
		}
		Array.Copy(wet, buf, buf.Length);
	}

	private static float SoftClip(float[] buf)
	{
		float peak = 0f;
		for (int i = 0; i < buf.Length; i++)
		{
			buf[i] = (float)Math.Tanh(buf[i] * 0.9) * 0.9f;
			peak = Math.Max(peak, Math.Abs(buf[i]));
		}
		return peak;
	}

	// ------------------------------------------------------------ SFX (§7)

	private float[] RenderTick()
	{
		var rng = new Random(1);
		float[] buf = Silence(0.035);
		for (int i = 0; i < buf.Length; i++)
		{
			double t = i / (double)Rate;
			buf[i] = Square(t, 1560) * 0.05f * Env(t, 0.035, 0.001, 0.01f)
			       + Noise(rng, 0.06f) * (float)Math.Exp(-t * 200);
		}
		return buf;
	}

	private float[] RenderForward()
	{
		var rng = new Random(2);
		float[] buf = Silence(0.7);
		var bp = new Biquad();
		var sawLp = new Biquad();
		for (int i = 0; i < buf.Length; i++)
		{
			double t = i / (double)Rate;
			// Organ A-add9 stab: 440, 554.37, 659.25, 987.77, 1318.5 + harmonics 1-6.
			float organ = 0;
			double[] freqs = { 440, 554.37, 659.25, 987.77, 1318.5 };
			foreach (double f in freqs)
				for (int h = 1; h <= 6; h++)
					organ += Sine(t, f * h, 0.06f / h);
			// Brass saw edge with LP sweep 700 -> 3400.
			float cutoff = (float)(700 + (3400 - 700) * Math.Min(1, t / 0.3));
			sawLp.Lowpass(cutoff);
			float brass = sawLp.Process(Saw(t, 220, 0.05f) + Saw(t, 277.18, 0.05f) + Saw(t, 329.63, 0.05f));
			// Timpani sine 130 -> 62.
			float fTim = (float)(130 - 68 * Math.Min(1, t / 0.5));
			float timpani = Sine(t, fTim, 0.12f * (float)Math.Exp(-t * 4));
			// Shimmer noise.
			float shim = Noise(rng, 0.02f) * (float)Math.Exp(-t * 6);
			buf[i] = (organ + brass + timpani + shim) * Env(t, 0.7, 0.01, 0.25);
		}
		SoftClip(buf);
		return buf;
	}

	private float[] RenderBack()
	{
		var rng = new Random(3);
		float[] buf = Silence(0.6);
		for (int i = 0; i < buf.Length; i++)
		{
			double t = i / (double)Rate;
			// Glissando chords 659->392, 554->330, 440->262.
			float g1 = Sine(t, (float)(659 - (659 - 392) * Math.Min(1, t / 0.5)), 0.07f);
			float g2 = Sine(t, (float)(554 - (554 - 330) * Math.Min(1, t / 0.5)), 0.07f);
			float g3 = Sine(t, (float)(440 - (440 - 262) * Math.Min(1, t / 0.5)), 0.07f);
			float fall = Sine(t, (float)(196 - 114 * Math.Min(1, t / 0.5)), 0.1f);
			float breath = Noise(rng, 0.03f) * (float)Math.Exp(-t * 5);
			buf[i] = (g1 + g2 + g3 + fall + breath) * Env(t, 0.6, 0.01, 0.2);
		}
		SoftClip(buf);
		return buf;
	}

	private float[] RenderError()
	{
		float[] buf = Silence(0.3);
		for (int i = 0; i < buf.Length; i++)
		{
			double t = i / (double)Rate;
			float beat = t < 0.13 ? Square(t, 164.8, 0.12f) : (t >= 0.13 && t < 0.26 ? Square(t - 0.13, 155.6, 0.12f) : 0f);
			buf[i] = beat * Env(t, 0.3, 0.002, 0.04f);
		}
		return buf;
	}

	private float[] RenderStart()
	{
		var fwd = RenderForward();
		float[] buf = new float[Math.Max(fwd.Length, (int)(0.95 * Rate))];
		Array.Copy(fwd, buf, fwd.Length);
		// Rising triangle arp 880 / 1108.7 / 1318.5 / 1760 at 90ms spacing.
		double[] freqs = { 880, 1108.7, 1318.5, 1760 };
		for (int n = 0; n < freqs.Length; n++)
		{
			int at = (int)((0.34 + n * 0.09) * Rate);
			float[] note = Silence(0.25);
			for (int i = 0; i < note.Length; i++)
			{
				double t = i / (double)Rate;
				double ph = freqs[n] * t;
				float tri = (float)(2.0 * Math.Abs(ph - Math.Floor(ph + 0.5)) - 1.0);
				note[i] = tri * 0.09f * Env(t, 0.25, 0.005, 0.08);
			}
			AddMix(buf, note, at);
		}
		SoftClip(buf);
		return buf;
	}

	// ------------------------------------------------------------ Music (§7)

	/// <summary>Renders the 64-step (4-bar) loop. Chords Am-F-C-G, roots
	/// 55 / 43.65 / 65.41 / 49 Hz. DnB: kick 0,10; snare 4,12; hats evens;
	/// reese bass; pad; square arp through delay. Gabba: four-on-floor
	/// tanh-distorted kicks; hoover stabs at 6,11,14.</summary>
	private static float[] RenderMusic(float bpm, bool dnb)
	{
		double stepDur = 60.0 / bpm / 4.0;
		int steps = 64;
		float[] buf = Silence(steps * stepDur + 0.4);
		var rng = new Random(dnb ? 11 : 12);
		double[] roots = { 55.00, 43.65, 65.41, 49.00 };
		// Chord tones (semitones from root): Am = 0,3,7,12; F = 0,4,7,12; C = 0,4,7,12; G = 0,4,7,12.
		int[][] chords =
		{
			new[] { 0, 3, 7, 12 },
			new[] { 0, 4, 7, 12 },
			new[] { 0, 4, 7, 12 },
			new[] { 0, 4, 7, 12 },
		};

		for (int s = 0; s < steps; s++)
		{
			int bar = s / 16, st = s % 16;
			int at = (int)(s * stepDur * Rate);
			double t0 = s * stepDur;
			double root = roots[bar];

			// Kicks.
			bool kick = dnb ? (st == 0 || st == 10) : (st % 4 == 0);
			if (kick)
			{
				float[] k = Silence(0.22);
				for (int i = 0; i < k.Length; i++)
				{
					double t = i / (double)Rate;
					float f = (float)(120 * Math.Exp(-t * 18) + 45);
					float v = Sine(t, f, 0.5f * (float)Math.Exp(-t * 9));
					if (!dnb) v = (float)Math.Tanh(v * 3.0) * 0.5f; // gabba distortion
					k[i] = v;
				}
				AddMix(buf, k, at);
			}
			// Snares (dnb only).
			if (dnb && (st == 4 || st == 12))
			{
				float[] sn = Silence(0.16);
				for (int i = 0; i < sn.Length; i++)
				{
					double t = i / (double)Rate;
					sn[i] = Noise(rng, 0.22f) * (float)Math.Exp(-t * 26);
				}
				AddMix(buf, sn, at);
			}
			// Hats on evens (dnb), accented on quarters.
			if (dnb && st % 2 == 0)
			{
				float acc = st % 4 == 0 ? 0.09f : 0.05f;
				float[] ht = Silence(0.05);
				for (int i = 0; i < ht.Length; i++)
				{
					double t = i / (double)Rate;
					ht[i] = Noise(rng, acc) * (float)Math.Exp(-t * 90);
				}
				AddMix(buf, ht, at);
			}
			// Reese bass stab on bar starts + mid-bar.
			if (st == 0 || st == 8)
			{
				float[] b = Silence(0.4);
				for (int i = 0; i < b.Length; i++)
				{
					double t = i / (double)Rate;
					float saw = Saw(t, root * 2, 0.16f) + Saw(t, root * 2 * 1.005, 0.16f);
					var lp = new Biquad();
					lp.Lowpass(400);
					b[i] = lp.Process(saw) * Env(t, 0.4, 0.005, 0.1);
				}
				AddMix(buf, b, at);
			}
			// Hoover stabs (gabba) at 6, 11, 14.
			if (!dnb && (st == 6 || st == 11 || st == 14))
			{
				float[] h = Silence(0.18);
				for (int i = 0; i < h.Length; i++)
				{
					double t = i / (double)Rate;
					h[i] = (Saw(t, root * 4, 0.1f) + Square(t, root * 4, 0.06f)) * Env(t, 0.18, 0.002, 0.05);
				}
				AddMix(buf, h, at);
			}
			// Pad: whole-bar chord, detuned saws through LP.
			if (st == 0)
			{
				float[] p = Silence(16 * stepDur);
				foreach (int semi in chords[bar])
				{
					float f = (float)(root * 4 * Math.Pow(2, semi / 12.0));
					for (int i = 0; i < p.Length; i++)
					{
						double t = i / (double)Rate;
						p[i] += (Saw(t, f, 0.028f) + Saw(t, f * 1.004, 0.028f));
					}
				}
				var padLp = new Biquad();
				padLp.Lowpass(1800);
				for (int i = 0; i < p.Length; i++) p[i] = padLp.Process(p[i]) * Env(i / (double)Rate, 16 * stepDur, 0.3, 0.6);
				AddMix(buf, p, at);
			}
			// Square arp; dnb sends the arp (only, per §7) through the delay.
			if (dnb && st % 4 == 2)
			{
				int semi = chords[bar][(s / 4) % 4];
				float f = (float)(root * 8 * Math.Pow(2, semi / 12.0));
				float[] a = Silence(0.12);
				for (int i = 0; i < a.Length; i++)
				{
					double t = i / (double)Rate;
					a[i] = Square(t, f, 0.05f) * Env(t, 0.12, 0.002, 0.04);
				}
				if (dnb)
				{
					// §7: the arp is the delay's input; only the wet returns
					// (dry stays at the original AddMix gain). The delay span
					// runs from the arp's position so its ring-out tail folds
					// with the dry loop exactly like the rest of the mix.
					float[] send = new float[buf.Length - at];
					Array.Copy(a, send, a.Length);
					ApplyDelay(send, bpm);
					for (int i = 0; i < a.Length; i++)
						send[i] -= a[i]; // strip dry, keep filtered echoes only
					AddMix(buf, send, at);
				}
				else
				{
					AddMix(buf, a, at);
				}
			}
		}

		// Seamless loop: fold the ring-out tail back onto the head FIRST, so
		// the summed loop point then goes through the soft-clip once (clipping
		// before folding could clip the head+tail sum at the loop start).
		int loopLen2 = (int)(steps * stepDur * Rate);
		int tail = buf.Length - loopLen2;
		if (tail > 0 && tail < loopLen2)
		{
			for (int i = 0; i < tail; i++)
				buf[i] += buf[loopLen2 + i];
			Array.Resize(ref buf, loopLen2);
		}
		SoftClip(buf);
		return buf;
	}
}
