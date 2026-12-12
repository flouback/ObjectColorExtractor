---
name: publish-model
description: Prepare a model folder for the static site (chunks + manifest.json) and verify the hosted copy the app downloads from. Use when changing model, re-hosting, or when the in-app download fails.
---

# Publish and verify the hosted model

1. Build the site files:
   ```bash
   python3 tools/publish_model.py models/qwen2.5-0.5b-int4 site/models/qwen2.5-0.5b-int4
   ```
   Files over 24 MiB become `.partNNN` chunks (`--chunk-mb` to change). `site/` is git-ignored.
2. The user uploads `site/models/...` to their static site themselves. Do not upload for them
   unless they ask.
3. Verify the hosted copy (read-only):
   ```bash
   B=https://flouback.com/ai/models/qwen2.5-0.5b-int4/
   curl -sS -o /tmp/m.json -w "%{http_code}\n" ${B}manifest.json
   python3 -I -c "import json,urllib.parse;m=json.load(open('/tmp/m.json'));[print(urllib.parse.urljoin('$B',p['url']),p['size']) for f in m['files'] for p in f['parts']]" |
   while read u s; do l=$(curl -sI "$u" | tr -d '\r' | awk 'tolower($1)=="content-length:"{print $2}'); [ "$l" = "$s" ] || echo "BAD $u $l != $s"; done
   ```
   Last check: manifest 200, 43 parts, all sizes matched.
4. If the URL changes, update `MauiProgram.ModelBaseUrl` (trailing `/`, https) and the README.
5. A new model version uses a new folder name: the app does not detect updates yet.
