"""Usage: build.py <launcher exe> <output folder> <download base url>
Turns config.json and pack/ into the files of the "live" release."""
import hashlib, json, pathlib, shutil, sys

exe, out, base = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]), sys.argv[3].rstrip("/")
root = pathlib.Path(__file__).parent
blobs = out / "blobs"
blobs.mkdir(parents=True, exist_ok=True)


def publish(file):
    with file.open("rb") as f:
        sha = hashlib.file_digest(f, "sha256").hexdigest()
    shutil.copyfile(file, blobs / sha)
    return {"url": f"{base}/{sha}", "sha256": sha}


manifest = json.loads((root / "config.json").read_text("utf-8"))
keep = manifest.pop("keepIfContains")
manifest["launcher"] = publish(exe)
for key, folder in ("files", root / "pack"), ("testFiles", root / "pack-test"):
    manifest[key] = [
        {"path": path, **publish(f), **({"keepIfContains": keep[path]} if path in keep else {})}
        for f in sorted(folder.rglob("*"))
        if f.is_file() and f.name != ".gitkeep"
        for path in [f.relative_to(folder).as_posix()]
    ]
shutil.copyfile(exe, out / "KokiRP-Launcher.exe")
(out / "manifest.json").write_text(json.dumps(manifest, indent=1), "utf-8")
