"""Thin stdlib-only ComfyUI HTTP client (http://localhost:8188)."""

import json
import mimetypes
import time
import urllib.parse
import urllib.request
import uuid
from pathlib import Path

SERVER = "http://localhost:8188"


def _read_json(request, timeout=30):
    with urllib.request.urlopen(request, timeout=timeout) as resp:
        return json.loads(resp.read().decode("utf-8"))


def _server(server=None):
    return (server or SERVER).rstrip("/")


def object_info(server=None) -> dict:
    with urllib.request.urlopen(_server(server) + "/object_info", timeout=60) as resp:
        return json.loads(resp.read().decode("utf-8"))


def upload_image(path, server=None, subfolder="") -> str:
    """POST /upload/image; returns the LoadImage name (`subfolder/name` if in a subfolder)."""
    path = Path(path)
    boundary = "----char3d" + uuid.uuid4().hex
    filename = path.name
    ctype = mimetypes.guess_type(filename)[0] or "application/octet-stream"
    data = path.read_bytes()
    parts = []
    parts.append(
        f"--{boundary}\r\nContent-Disposition: form-data; name=\"overwrite\"\r\n\r\ntrue\r\n".encode())
    parts.append(
        f"--{boundary}\r\nContent-Disposition: form-data; name=\"type\"\r\n\r\ninput\r\n".encode())
    if subfolder:
        parts.append(
            f"--{boundary}\r\nContent-Disposition: form-data; name=\"subfolder\"\r\n\r\n"
            f"{subfolder}\r\n".encode())
    parts.append(
        f"--{boundary}\r\nContent-Disposition: form-data; name=\"image\"; filename=\"{filename}\"\r\n"
        f"Content-Type: {ctype}\r\n\r\n".encode() + data + b"\r\n")
    parts.append(f"--{boundary}--\r\n".encode())
    body = b"".join(parts)
    req = urllib.request.Request(
        _server(server) + "/upload/image", data=body, method="POST",
        headers={"Content-Type": f"multipart/form-data; boundary={boundary}"})
    out = _read_json(req, timeout=120)
    name = out.get("name")
    if not name:
        raise RuntimeError(f"upload_image failed for {path}: {out}")
    sub = out.get("subfolder") or ""
    return f"{sub}/{name}" if sub else name


def submit(graph: dict, server=None) -> str:
    body = json.dumps({"prompt": graph, "client_id": uuid.uuid4().hex}).encode("utf-8")
    req = urllib.request.Request(
        _server(server) + "/prompt", data=body, method="POST",
        headers={"Content-Type": "application/json"})
    out = _read_json(req, timeout=60)
    if "prompt_id" not in out:
        raise RuntimeError(f"submit failed: {out}")
    return out["prompt_id"]


def wait(prompt_id: str, timeout_s: int = 3600, server=None, poll_s: float = 2.0) -> dict:
    """Poll /history/{id} until the prompt finishes; return its history entry."""
    deadline = time.time() + timeout_s
    url = _server(server) + f"/history/{prompt_id}"
    while True:
        with urllib.request.urlopen(url, timeout=30) as resp:
            hist = json.loads(resp.read().decode("utf-8"))
        entry = hist.get(prompt_id)
        if entry:
            status = entry.get("status", {})
            if status.get("status_str") == "error":
                raise RuntimeError(
                    f"ComfyUI prompt {prompt_id} failed: "
                    f"{json.dumps(status.get('messages', []), ensure_ascii=False)[:2000]}")
            if status.get("completed") or entry.get("outputs"):
                return entry
        if time.time() > deadline:
            raise TimeoutError(f"ComfyUI prompt {prompt_id} did not finish in {timeout_s}s")
        time.sleep(poll_s)


def output_filenames(entry: dict, node_id: str) -> list:
    """Filenames (with subfolder prefix when present) saved by a node in a history entry."""
    outs = entry.get("outputs", {}).get(str(node_id), {})
    found = []
    values = outs.get("images") or outs.get("3d") or outs.get("gifs") or []
    if isinstance(outs, dict):
        # some save nodes use other list-valued keys
        for key, value in outs.items():
            if isinstance(value, list) and value is not values:
                for item in value:
                    if isinstance(item, dict) and "filename" in item:
                        sub = item.get("subfolder") or ""
                        name = f"{sub}/{item['filename']}" if sub else item["filename"]
                        if name not in found:
                            found.append(name)
    for item in values:
        if isinstance(item, dict) and "filename" in item:
            sub = item.get("subfolder") or ""
            name = f"{sub}/{item['filename']}" if sub else item["filename"]
            if name not in found:
                found.append(name)
    return found


def output_entries(entry: dict, node_id: str) -> list:
    """Raw file dicts {filename, subfolder, type} saved by a node."""
    outs = entry.get("outputs", {}).get(str(node_id), {})
    items = []
    for value in outs.values():
        if isinstance(value, list):
            for item in value:
                if isinstance(item, dict) and "filename" in item:
                    items.append(item)
    return items


def fetch_output(filename: str, subfolder: str, dest, server=None, kind: str = "output") -> Path:
    """GET /view and write bytes to dest."""
    dest = Path(dest)
    dest.parent.mkdir(parents=True, exist_ok=True)
    query = urllib.parse.urlencode(
        {"filename": filename, "subfolder": subfolder or "", "type": kind})
    with urllib.request.urlopen(_server(server) + "/view?" + query, timeout=300) as resp:
        dest.write_bytes(resp.read())
    return dest
