---
name: eval-prompts
description: Score the extraction prompts in Services/ExtractionPrompt.cs against tools/eval/cases.txt on the Mac, without the app. Use after any change to prompt text, parsing, or the color check, and before claiming a prompt change helps.
---

# Evaluate the prompts

The script reads both prompts directly from `Services/ExtractionPrompt.cs` and mirrors the C#
checks. `ColorCheckMessage` must remain the second `"""` block in that file.

1. One-time setup (ask the user before installing packages):
   ```bash
   python3 -m venv .venv
   .venv/bin/pip install onnxruntime-genai==0.20.0
   ```
2. Needs the model in `models/qwen2.5-0.5b-int4/` (README, "Getting the model").
3. Run from the project folder:
   ```bash
   .venv/bin/python tools/eval/eval.py . models/qwen2.5-0.5b-int4 tools/eval/cases.txt
   ```
4. Baseline: **12/15**. Known failures: "old wooden chair" (object), "german engineer ...
   silver car" (silver classed as material), "happy child ... yellow kite" (object).
   Report the new score and every changed line; do not accept regressions silently.
5. Rules:
   - No color word lists (the user rejected them).
   - Do not add test-case words to prompt hints or examples just to pass; add new cases to
     `cases.txt` instead.
   - If you change C# parsing or checks, update `eval.py` to match.
