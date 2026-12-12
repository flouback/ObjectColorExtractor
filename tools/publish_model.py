#!/usr/bin/env python3
"""Prepare a model folder for hosting on a static site.

Splits large files into chunks (many static hosts cap the size of a single
file) and writes manifest.json, which the app reads to know what to download
and how to verify it (SHA-256 per chunk and per file).

Usage:
    python3 tools/publish_model.py models/qwen2.5-0.5b-int4 site/models/qwen2.5-0.5b-int4
    python3 tools/publish_model.py <model_dir> <out_dir> --name qwen2.5-0.5b-int4 --chunk-mb 24

Upload the contents of <out_dir> to your site, then set ModelBaseUrl in
MauiProgram.cs to the URL of that folder (ending with '/').
"""
import argparse
import hashlib
import json
import os
import sys

BUF = 1024 * 1024


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("model_dir")
    ap.add_argument("out_dir")
    ap.add_argument("--name", default=None, help="model name stored in the manifest")
    ap.add_argument("--chunk-mb", type=int, default=24,
                    help="max chunk size in MiB (default 24, fits hosts with a 25 MiB file limit)")
    args = ap.parse_args()

    chunk_size = args.chunk_mb * 1024 * 1024
    os.makedirs(args.out_dir, exist_ok=True)
    files = []

    for name in sorted(os.listdir(args.model_dir)):
        src = os.path.join(args.model_dir, name)
        if not os.path.isfile(src) or name.startswith("."):
            continue

        size = os.path.getsize(src)
        whole = hashlib.sha256()
        parts = []
        single = size <= chunk_size

        with open(src, "rb") as f:
            index = 0
            while True:
                part_name = name if single else f"{name}.part{index:03d}"
                part_hash = hashlib.sha256()
                written = 0
                with open(os.path.join(args.out_dir, part_name), "wb") as out:
                    while written < chunk_size:
                        block = f.read(min(BUF, chunk_size - written))
                        if not block:
                            break
                        out.write(block)
                        whole.update(block)
                        part_hash.update(block)
                        written += len(block)
                if written == 0 and index > 0:
                    os.remove(os.path.join(args.out_dir, part_name))
                    break
                parts.append({"url": part_name, "size": written, "sha256": part_hash.hexdigest()})
                index += 1
                if single or written < chunk_size:
                    break

        files.append({"path": name, "size": size, "sha256": whole.hexdigest(), "parts": parts})
        print(f"{name}: {size:,} bytes in {len(parts)} part(s)")

    manifest = {
        "name": args.name or os.path.basename(os.path.normpath(args.model_dir)),
        "totalSize": sum(f["size"] for f in files),
        "files": files,
    }
    with open(os.path.join(args.out_dir, "manifest.json"), "w") as m:
        json.dump(manifest, m, indent=2)
    print(f"manifest.json: {len(files)} files, {manifest['totalSize']:,} bytes total")
    return 0


if __name__ == "__main__":
    sys.exit(main())
