#!/usr/bin/env python3
"""Check Translations/<Language>/quests.json against the English compiled into Localization/English/*.cs (9L schema).
Copied from AwayFromHome's tools/check_translations.py (itself DvergrAllies'), token prefix qst_.

Every check ends PASS or FAIL with a denominator. A missing key is not an error (English shows), only reported.
  python -X utf8 -I tools/check_translations.py
"""
import json
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
LANGS = ["English", "German", "French", "Spanish", "Portuguese_Brazilian", "Russian", "Polish", "Chinese", "Korean", "Japanese"]
FORBIDDEN = set(" (){}[]+-!?/\\&%,.:-=<>\n'")     # where Valheim's Localization ends a $word, and the apostrophe the recipe forbids
PREFIX = "qst_"

english = {}
checks, fails, notes = 0, [], []
lines = []      # one PASS or FAIL line per thing checked, so a design check can cite it (a summary alone cannot be cited)


def line(before, what):
    lines.append(("PASS  " if len(fails) == before else "FAIL  ") + what)


def need(ok, msg):
    global checks
    checks += 1
    if not ok:
        fails.append(msg)


# the compiled English: every { "qst_key", "text" } line of every area file
for path in sorted((ROOT / "Localization" / "English").glob("*.cs")):
    for key, text in re.findall(r'\{\s*"(' + PREFIX + r'\w+)",\s*"((?:[^"\\]|\\.)*)"\s*\}', path.read_text(encoding="utf-8")):
        need(key not in english, f"the English key {key} is defined twice ({path.name})")
        english[key] = json.loads('"' + text + '"')

mark = len(fails)
need(len(english) > 0, "no English dictionary found in Localization/English")
for key in english:
    need(not (set(key) & FORBIDDEN), f"token {key} holds a character that ends a Valheim $word")
line(mark, f"English: {len(english)} tokens compiled in, none defined twice, every name a whole Valheim word")

# every key the code asks for by name. The windows call QText.L("qst_...") and QuestText.Say("qst_..."); a key is always a
# whole string literal, so any literal that is exactly a qst_ word counts as a use.
code = ""
for path in ROOT.rglob("*.cs"):
    rel = path.relative_to(ROOT).parts
    if rel[0] in ("bin", "obj", "tools", ".claude", "art", "docs", "HexiumDist", "Unity") or rel[0].startswith("review") or rel[:2] == ("Localization", "English"):
        continue
    code += path.read_text(encoding="utf-8")
used = set(re.findall(r'"(' + PREFIX + r'[a-z0-9_]+)"', code))
used = {k for k in used if not k.endswith("_")}          # a built prefix is not a token (9L trap 10)
mark = len(fails)
for key in sorted(used):
    need(key in english, f"code uses {key} but it has no English text")
line(mark, f"every token the code asks for has English text ({len(used)} tokens)")
mark = len(fails)
unused = sorted(set(english) - used)
need(not unused, f"English has tokens nothing uses: {', '.join(unused)}")
line(mark, "English has no token that nothing uses")

for lang in LANGS:
    mark = len(fails)
    path = ROOT / "Translations" / lang / "quests.json"
    need(path.is_file(), f"{lang}: {path.relative_to(ROOT)} missing")
    if not path.is_file():
        line(mark, f"{lang}: the translation file")
        continue
    raw = path.read_bytes()
    need(not raw.startswith(b"\xef\xbb\xbf"), f"{lang}: file has a UTF-8 BOM")
    try:
        data = json.loads(raw.decode("utf-8"))
    except Exception as e:      # noqa: BLE001
        need(False, f"{lang}: not valid UTF-8 JSON ({e})")
        line(mark, f"{lang}: the translation file")
        continue
    for key, text in data.items():
        need(key in english, f"{lang}: unknown key {key}")
        need(isinstance(text, str), f"{lang}: {key} is not a string")
        if key not in english or not isinstance(text, str):
            continue
        want = sorted(set(re.findall(r"\$\d", english[key])))
        need(sorted(set(re.findall(r"\$\d", text))) == want, f"{lang}: {key} must keep the placeholders {want}")
        need(re.search(r"\$(?!\d)", text) is None, f"{lang}: {key} holds a '$' that is not $1/$2/$3 (Valheim would read it as a token)")
        need(re.search(r"\[[A-Za-z0-9_]+\]", text) is None, f"{lang}: {key} holds [word], which reads as a missing token")
    if lang == "English":
        need(data == english, "English JSON differs from the English compiled into Localization/English")
    missing = [k for k in english if not data.get(k)]
    line(mark, f"{lang}: valid UTF-8 JSON with no BOM, no unknown key, every placeholder kept, no stray $ or [word]"
               + (", and identical to the compiled English" if lang == "English" else f"; {len(english) - len(missing)} of {len(english)} keys translated"))
    notes.append(f"{lang}: {len(english) - len(missing)} of {len(english)} keys" + (f" (English shows for: {', '.join(missing)})" if missing else ""))

print(f"  English has {len(english)} tokens; the code uses {len(used)}")
for n in notes:
    print("  " + n)
for l in lines:
    print(l)
print(f"check_translations: {len(fails)} failed of {checks} checks -> {'PASS' if not fails else 'FAIL'}")
for f in fails:
    print("  FAIL", f)
sys.exit(1 if fails else 0)
