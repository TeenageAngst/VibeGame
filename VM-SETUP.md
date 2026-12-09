# VibeGame — VM setup (Muse VM, Ubuntu 24.04)

Godot + .NET are installed in this VM only. Nothing here touches the
clean clone (`~/workspace/vibegame`) or any GitHub remote. The fork repo
has no remote configured and nothing has been pushed.

## Versions and paths

- **Godot 4.7.2 stable Mono (C#) Linux x86_64**
  - Binary: `~/workspace/tools/godot-4.7-mono/Godot_v4.7.2-stable_mono_linux.x86_64`
  - Reports: `4.7.2.stable.mono.official.ed1daf0bf`
  - Source: official Godot GitHub release
    `github.com/godotengine/godot/releases/download/4.7.2-stable/Godot_v4.7.2-stable_mono_linux_x86_64.zip`
    (107,698,034 bytes, SHA-256
    `129f82db7bafd54ae14bb5bb284041c73860e8c7a009a3a026ca5e946cbff247`,
    `unzip -t` clean). Zip kept at
    `~/workspace/tools/Godot_v4.7.2-stable_mono_linux_x86_64.zip`.
  - Matches the project: `VibeGame.csproj` uses `Godot.NET.Sdk/4.7.2`,
    `project.godot` targets features `4.7`.
- **.NET SDK 8.0.428** (matches `TargetFramework net8.0` in
  `VibeGame.csproj`)
  - Install dir: `~/.dotnet` (`dotnet` on `PATH` via
    `DOTNET_ROOT=$HOME/.dotnet`)
  - Source: official Microsoft builds
    `https://builds.dotnet.microsoft.com/dotnet/Sdk/8.0.428/dotnet-sdk-8.0.428-linux-x64.tar.gz`
    (217,266,728 bytes, SHA-256
    `6f8b64ef9644b11bcab6748ebfec088d2ae4868df26204bb2354c3ada0f09cbe`).
    Tarball kept at `~/workspace/tools/dotnet-sdk-8.0.428-linux-x64.tar.gz`.
  - Runtimes present: `Microsoft.NETCore.App 8.0.34`,
    `Microsoft.AspNetCore.App 8.0.34`.
  - Install note: the stock `dotnet-install.sh` fails in this VM because
    GNU tar run as root tries to `chown` archived files to uid/gid 2001
    and the container forbids it. The working install was a manual
    download + `tar --no-same-owner -xzf` into `~/.dotnet`.

## Verify the installs

```sh
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
dotnet --version            # 8.0.428
dotnet --list-sdks          # 8.0.428
~/workspace/tools/godot-4.7-mono/Godot_v4.7.2-stable_mono_linux.x86_64 --version
# 4.7.2.stable.mono.official.ed1daf0bf
```

## Import / build / run (from the fork root)

```sh
cd ~/workspace/vibegame-fork
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
GODOT=~/workspace/tools/godot-4.7-mono/Godot_v4.7.2-stable_mono_linux.x86_64

# Import resources (generates .godot/, imports the 460 Kenney textures)
$GODOT --headless --editor --path "$PWD" --import

# Build the C# project (README step)
dotnet build VibeGame.csproj -c Debug

# Smoke test: run the game headless for 180 frames (~3s) and quit
$GODOT --headless --path "$PWD" --quit-after 180
```

## Smoke-test result (2026-12-09)

- Import: clean, 460 steps, no errors after the fixes below.
- `dotnet build`: **succeeded, 0 warnings, 0 errors**;
  `VibeGame.dll` at `.godot/mono/temp/bin/Debug/VibeGame.dll`.
- Headless run (`--quit-after 180`): **exit 0, no errors in the log** —
  main scene loads, all textures resolve, all `GetNode` paths resolve,
  `_Ready` / physics loop run. This proves the scene loads and
  initializes; it does **not** prove gameplay (no input was simulated:
  no planting, harvesting, selling, or combat was exercised).

## Fixes made in the fork to get it building

1. `scenes/Main.tscn`: stripped a UTF-8 BOM (`EF BB BF`) at the start
   of the file. Godot 4.7.2's text-scene parser rejects it
   (`Parse Error: Expected '['`). The BOM is also present in the
   original repo's `Main.tscn` — worth stripping upstream too.
2. `scripts/Main.cs`: `PackedVector2Array` does not exist in Godot C# —
   replaced the three critter `Polygon` assignments with `Vector2[]`.
3. `scripts/Main.cs`: `Color.White` does not exist in Godot C# —
   changed to `Colors.White` in `InfluenceTint`.

## Known quirks

- `godot --headless --editor --build-solutions` is flaky in this VM:
  it hung once at "Loading editor layout" under memory pressure
  (VM has ~8 GB RAM, little free) and was killed by `timeout`. The
  direct `dotnet build` is the reliable build path here; on a machine
  with more RAM the editor build should be fine.
- The editor shutdown prints harmless noise (`Unreferenced static
  string`, `RID allocations ... leaked at exit`) when killed by timeout.
- `project.godot` and `VibeGame.csproj` also start with a UTF-8 BOM;
  Godot and MSBuild both tolerate those, so they were left alone.
