"""Runs the app's extraction pipeline on the Mac, without the app.

Reads both prompts straight from Services/ExtractionPrompt.cs, so it always tests the
current prompt text. Mirrors the C# logic: JSON parse, the appears-in-sentence check,
and the second "what kind of word" model call for colors. Qwen chat format only.

Usage (from the project folder):
  python3 -m venv .venv && .venv/bin/pip install onnxruntime-genai==0.20.0
  .venv/bin/python tools/eval/eval.py . models/qwen2.5-0.5b-int4 tools/eval/cases.txt

cases.txt: one case per line, "sentence|expected object|expected color" (empty = absent).
Keep it in step with the C# code: if you change parsing or checks in ExtractionPrompt.cs
or OnnxGenAiExtractor.cs, change this file too.
"""
import sys, json, re
import onnxruntime_genai as og
proj, model_dir = sys.argv[1], sys.argv[2]
cs = open(proj + "/Services/ExtractionPrompt.cs").read()
def raw_block(b):
    lines = b.split("\n")[1:-1]
    ind = min(len(l) - len(l.lstrip()) for l in lines if l.strip())
    return "\n".join(l[ind:] for l in lines)
parts = cs.split('"""')
SYSTEM = raw_block(parts[1]); CHECK = raw_block(parts[3])
SEP = r"[ \-,.!?;:\"']+"
def words(t): return [w for w in re.split(SEP, t.lower()) if w]
def appears(v, s): sw = set(words(s)); return all(x in sw for x in words(v))
def match(t, s):
    d=0; ins=False; i=s
    while i < len(t):
        c=t[i]
        if ins:
            if c=='\\': i+=1
            elif c=='"': ins=False
        elif c=='"': ins=True
        elif c=='{': d+=1
        elif c=='}':
            d-=1
            if d==0: return i
        i+=1
    return -1
model = og.Model(model_dir); tok = og.Tokenizer(model)
def gen(system, user, n):
    st = tok.create_stream(); p = og.GeneratorParams(model); p.set_search_options(max_length=1024, do_sample=False)
    g = og.Generator(model, p)
    g.append_tokens(tok.encode(f"<|im_start|>system\n{system}<|im_end|>\n<|im_start|>user\n{user}<|im_end|>\n<|im_start|>assistant\n"))
    out = []
    for _ in range(n):
        if g.is_done(): break
        g.generate_next_token(); out.append(st.decode(g.get_sequence(0)[-1]))
    return "".join(out)
cases = [l.rstrip("\n").split("|") for l in open(sys.argv[3]) if l.strip()]
ok = 0
for sent, exp_o, exp_c in cases:
    stream = tok.create_stream()
    p = og.GeneratorParams(model); p.set_search_options(max_length=1024, do_sample=False)
    g = og.Generator(model, p)
    g.append_tokens(tok.encode(f"<|im_start|>system\n{SYSTEM}<|im_end|>\n<|im_start|>user\nSentence: {sent.strip()}<|im_end|>\n<|im_start|>assistant\n"))
    out = []
    for _ in range(64):
        if g.is_done(): break
        g.generate_next_token(); out.append(stream.decode(g.get_sequence(0)[-1]))
    raw = "".join(out); s = raw.find("{"); e = match(raw, s) if s >= 0 else -1
    o = c = ""
    if e > 0:
        try:
            j = json.loads(raw[s:e+1]); o = (j.get("object") or "").strip().lower(); c = (j.get("color") or "").strip().lower()
        except Exception: pass
    fo = o if o and appears(o, sent) else ""
    fc = c if c and appears(c, sent) else ""
    if fc:
        kind = gen(CHECK, f"Word: {fc}", 4)
        if not kind.strip().lower().startswith("color"): fc = ""
    good = (fo, fc) == (exp_o, exp_c); ok += good
    print(f"{'PASS' if good else 'FAIL'} | {sent} | model: {o!r}/{c!r} | final: {fo!r}/{fc!r} | expected: {exp_o!r}/{exp_c!r}")
print(f"{ok}/{len(cases)} passed")
