"""shots-to-review.py <run folder> [--url <published page address>] [--out <folder>] [--plan <shots.json>]
shots-to-review.py --selftest

Turns the shots a client autotest run took (run-autotest.ps1 -Shots: <run>/shots/, shots-taken.json, results.tsv) into a REVIEW PAGE for the owner, to
libs-Tools/DYNAMIC-REVIEW-STANDARD-v1.md: Approve / Retake / Change, one card per picture, the picture whole, the claim from screenshots/shots.json, what the
machine saw in the frame, the facts (mod and game version, the DLL's hash, the run id, the date, the rig), a note on the choices made (the crop, the staging), a note box,
verdicts saved as they are clicked into the page's own database (collection "picks", one doc per picture, doc id = the file stem), and a "Copy verdicts" fallback.

Written 2026-12-14 from libs-Tools/review-kit/review-template.html (the kit has no README-shots template yet: review-kit/README.md, "Not here yet"); the template beside this
script, shots-review-template.html, is that lift. NOTHING IS PUBLISHED and NOTHING IS COPIED INTO screenshots/: the output is a folder review-shots-<run>/ (git-ignored by
`review*/`) holding index.html and img/NN-what.jpg. Publish it by hand: publish_files with index.html and img/, then declare the database once
({"db":{"rules":[{"path":"picks","read":"view","write":"admin"}]},"user":{}}), then build again with --url <the published address>. Read the verdicts back from the page's
`picks` collection before acting (the standard's section 3: say the tally with its total first).

Standard section 4 (the session's own checks before publishing) done here:
  - metadata stripped: every picture on the page is re-encoded JPEG quality 86 from the pixels, and the bytes are checked to hold no APP1..APP15 or COM segment;
  - sizes checked against README v4 section 5 (480-960 wide, 270-600 high, aspect 1.0-2.4, the hero 16:9 and 800+ wide, at most 350 KiB for the file that would ship) and the answer
    is printed on the card;
  - the page's script parses (node --check when node is installed; NOT ASSESSED otherwise, said);
  - privacy: the page holds no local path and no account name (the run's folder path, drive letters, the user's name are searched for); the run id (a timestamp) is the only trace of the run;
  - "look at every frame yourself": NOT done by this script. It cannot. The first thing to do with the page is to open every picture.

    python tools/shots-to-review.py %USERPROFILE%/valheim-testbed/autotest-questmod/runs/<stamp>
    python tools/shots-to-review.py --selftest        (builds a page from stand-in pictures in a temp folder and checks it)
Exit 0 built, 1 refused (every reason printed), 2 usage.
"""
import hashlib
import json
import os
import pathlib
import re
import shutil
import struct
import subprocess
import sys
import tempfile

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parent

try:
    from PIL import Image
except ImportError:  # pragma: no cover
    Image = None


def strip_jpeg_meta(b):
    """Drops APP1-APP15 and COM segments (EXIF, XMP, comments) from JPEG bytes; the kit's own function (make_review.py), kept here so this script stands alone."""
    out, i = bytearray(b[:2]), 2
    while i + 4 <= len(b) and b[i] == 0xFF and b[i + 1] != 0xDA:
        L = struct.unpack(">H", b[i + 2:i + 4])[0]
        if not (0xE1 <= b[i + 1] <= 0xEF or b[i + 1] == 0xFE):
            out += b[i:i + 2 + L]
        i += 2 + L
    out += b[i:]
    return bytes(out)


def jpeg_meta(b):
    """The names of APP1..APP15 / COM segments a JPEG's bytes hold (empty: clean)."""
    found, i = [], 2
    while i + 4 <= len(b) and b[i] == 0xFF and b[i + 1] != 0xDA:
        L = struct.unpack(">H", b[i + 2:i + 4])[0]
        if 0xE1 <= b[i + 1] <= 0xEF or b[i + 1] == 0xFE:
            found.append("FF%02X" % b[i + 1])
        i += 2 + L
    return found


def readme_rules(w, h, size, hero):
    """README v4 section 5 for the file that would ship: the reasons it is outside the rules (empty: inside)."""
    why = []
    if not 480 <= w <= 960: why.append(f"width {w} is outside 480-960")
    if not 270 <= h <= 600: why.append(f"height {h} is outside 270-600")
    if h and not 1.0 <= w / h <= 2.4: why.append(f"aspect {w / h:.2f} is outside 1.0-2.4")
    if hero and (w < 800 or not 1.70 <= w / max(h, 1) <= 1.80): why.append("the hero must be 16:9 and 800 wide or more")
    if size > 358400: why.append(f"{size / 1024:.0f} KiB is over 350 KiB")
    return why


def esc_json(v):
    return json.dumps(v, ensure_ascii=False).replace("<", "\\u003c")


def esc(t):
    return t.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace('"', "&quot;")


def read_results(run):
    """results.tsv lines of the shots (check names start 'SHnn '): {nn: (verdict, detail)}."""
    out = {}
    p = run / "results.tsv"
    if not p.exists():
        return out
    for line in p.read_text(encoding="utf-8-sig").splitlines()[1:]:
        c = line.split("\t")
        if len(c) >= 4:
            m = re.match(r"SH(\d\d) ", c[2])
            if m:
                out[m.group(1)] = (c[0], c[3])
    return out


def place_of(shot, plan):
    kind, covers = shot.get("kind", ""), shot.get("covers", "")
    if kind == "hero": return "the hero, before NEW IN"
    if kind == "new-in":
        item = next((x for x in plan.get("new_in", []) if x.get("id") == covers), None)
        return "NEW IN: " + (item["claim"] if item else covers)
    if kind == "window":
        item = next((x for x in plan.get("windows", []) if x.get("id") == covers), None)
        return "window chapter: " + (item["claim"] if item else covers)
    return "feature picture (" + covers + ")"


def build(run, out, url, plan_path):
    errors = []
    shots_dir = run / "shots"
    rec_path = shots_dir / "shots-taken.json"
    if not rec_path.exists():
        print(f"shots-to-review: REFUSED: {rec_path} does not exist (was the run made with run-autotest.ps1 -Shots?)")
        return 1
    rec = json.loads(rec_path.read_text(encoding="utf-8-sig"))
    plan_doc = json.loads(pathlib.Path(plan_path).read_text(encoding="utf-8-sig"))
    plan = plan_doc.get("plan", {})
    planned = plan_doc.get("shots", [])
    if Image is None:
        print("shots-to-review: REFUSED: Pillow (PIL) is not installed"); return 1
    results = read_results(run)
    taken = {s["file"]: s for s in rec.get("shots", [])}
    img_dir = out / "img"
    if out.exists():
        shutil.rmtree(out)
    img_dir.mkdir(parents=True)

    cards, made, bad = [], 0, 0
    for pl in planned:
        stem = pathlib.Path(pl["file"]).stem
        no = stem.split("-")[0]
        r = taken.get(pl["file"])
        card = {
            "key": stem, "no": no, "title": pl.get("claim", stem), "place": place_of(pl, plan), "claim": pl.get("claim", ""),
            "shows": pl.get("shows", ""), "must_show": pl.get("must_show", ""), "must_not_show": pl.get("must_not_show", ""),
            "image": "", "facts": [], "checks": [], "staging": "", "crop": "", "result": None,
        }
        res = results.get(no)
        if res:
            card["result"] = {"verdict": res[0], "detail": res[1]}
        if not r:
            card["staging"] = "This picture has no record in shots-taken.json: it was not taken in this run."
            cards.append(card); bad += 1
            continue
        src = shots_dir / pathlib.Path(pl["file"]).name
        if not src.exists():
            card["staging"] = "The record exists but the file is not in the run's shots folder."
            cards.append(card); bad += 1
            continue
        raw = src.read_bytes()
        digest = hashlib.sha256(raw).hexdigest()
        same = digest == r.get("sha256")
        if not same:
            errors.append(f"{src.name}: its sha256 {digest[:12]} is not the record's {str(r.get('sha256'))[:12]}")
        im = Image.open(src)
        w, h = im.size
        # the page picture: JPEG quality 86 from the pixels, no metadata (Dynamic Review Standard 2.6 and section 4)
        dst = img_dir / (stem + ".jpg")
        im.convert("RGB").save(dst, "JPEG", quality=86, optimize=True)
        b = dst.read_bytes()
        if jpeg_meta(b):
            b = strip_jpeg_meta(b); dst.write_bytes(b)
        if jpeg_meta(dst.read_bytes()):
            errors.append(f"{dst.name} still carries metadata segments")
        why = readme_rules(w, h, len(raw), pl.get("kind") == "hero")
        card["image"] = "img/" + dst.name
        card["facts"] = [
            ["mod", f"{rec.get('mod', '?')} {r.get('mod_version', '')}"], ["game", r.get("game_version", "")], ["DLL sha256", str(r.get("dll_sha256", ""))[:12]],
            ["run", rec.get("run", run.name)], ["date", r.get("date", "")], ["taken by", f"{r.get('method', '')}, {r.get('rig', '')}"],
            ["capture", r.get("resolution", "")], ["page size", f"{w}x{h}, {len(raw) / 1024:.0f} KiB, {r.get('encoding', '')}"],
            ["file hash is the record's", "yes" if same else "NO: " + digest[:12]],
            ["inside README v4 section 5", "yes" if not why else "NO: " + "; ".join(why)],
        ]
        card["checks"] = [{"check": c.get("check", ""), "ok": bool(c.get("ok")), "soft": bool(c.get("soft")), "seen": c.get("seen", "")} for c in r.get("frame_checks", [])]
        card["staging"] = r.get("staging", "")
        crop = r.get("crop") or [0, 0, 0, 0]
        card["crop"] = (f"Cut from the {r.get('resolution', '')} capture: box {crop[2]}x{crop[3]} at {crop[0]},{crop[1]}, scaled by {r.get('scale', 1)} (never up); "
                        f"the whole frame is kept in the run as {r.get('original', '')}. The picture on this page is a JPEG re-encoded for review; the file that would ship is the one in the run's shots folder.")
        cards.append(card); made += 1

    page = (HERE / "shots-review-template.html").read_text(encoding="utf-8")
    title = f"{rec.get('mod', 'The mod')} {rec.get('mod_version', '')}: the store page's pictures"
    lede = (f"{len(planned)} pictures planned for the store page, taken by the autotest on the release build (game {rec.get('game_version', '')}, run {rec.get('run', run.name)}); "
            f"{made} taken, {bad} not.")
    foot = (f"Round 1. Run {rec.get('run', run.name)}, DLL sha256 {str(rec.get('dll_sha256', ''))[:12]}, taken {rec.get('date', '')} by tools/quest-autotest/run-autotest.ps1 -Shots. "
            "The pictures are real captures of the game with its own windows; the page-size files are crops of the 1920x1080 frame. Nothing has been published or copied into the repository.")
    search = f"A review board of {len(planned)} store-page pictures of a game mod, with Approve, Retake and Change buttons and a note box per picture. Dark layout."
    for key, val in (("__TITLE__", esc(title)), ("__LEDE__", esc(lede)), ("__FOOT__", esc(foot)), ("__SEARCH__", esc(search)),
                     ("__SHOTS__", esc_json(cards)), ("__TOTAL__", str(len(planned))), ("__PAGE_URL__", esc_json(url))):
        if key not in page:
            errors.append(f"the template has no {key}")
        page = page.replace(key, val)
    left = re.findall(r"__[A-Z_]+__", page)
    if left:
        errors.append("unreplaced template tokens: " + ", ".join(sorted(set(left))))

    # privacy: no local path, no account name in the page
    user = os.environ.get("USERNAME") or os.environ.get("USER") or ""
    needles = [str(run), str(run).replace("\\", "/"), str(ROOT), str(ROOT).replace("\\", "/"), "C:\\Users", "C:/Users", "AppData", "/home/"]
    if len(user) >= 3: needles.append(user)
    for n in needles:
        if n and n.lower() in page.lower():
            errors.append(f"the page holds a private string: '{n}'")
    if errors:
        for e in errors: print("shots-to-review: REFUSED:", e)
        shutil.rmtree(out, ignore_errors=True)
        return 1
    (out / "index.html").write_text(page, encoding="utf-8", newline="\n")

    # the page's script parses
    parse = parse_check(out / "index.html")
    big = [f.name for f in img_dir.iterdir() if f.stat().st_size > 1024 * 1024]
    print(f"shots-to-review: {len(planned)} cards, {made} pictures from {run.name} ({bad} not taken), metadata checked on {len(list(img_dir.iterdir()))} JPEG(s) -> {out}")
    print(f"shots-to-review: page script {parse}")
    if big: print(f"shots-to-review: NOTE {len(big)} picture(s) over 1 MiB: {', '.join(big)}")
    print("shots-to-review: NOT PUBLISHED. Look at every picture first. Then: publish_files (index.html + img/), declare the database once, build again with --url, give the owner only the claude.ai link.")
    return 0


def parse_check(html_path):
    """Runs `node --check` on the page's script blocks; says NOT ASSESSED when node is not there."""
    node = shutil.which("node")
    if not node:
        return "NOT ASSESSED (node is not installed, so the script was not parse-checked)"
    text = html_path.read_text(encoding="utf-8")
    blocks = [b for b in re.findall(r"<script(?![^>]*application/json)[^>]*>(.*?)</script>", text, re.S)]
    if not blocks:
        return "FAIL (no script block found)"
    tmp = pathlib.Path(tempfile.mkdtemp())
    try:
        for i, b in enumerate(blocks):
            f = tmp / f"page{i}.js"
            f.write_text(b, encoding="utf-8")
            r = subprocess.run([node, "--check", str(f)], capture_output=True, text=True)
            if r.returncode != 0:
                return "FAIL: " + (r.stderr.strip().splitlines() or ["syntax error"])[-1]
        return f"PASS ({len(blocks)} block(s) parse)"
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


# ------------------------------------------------------------------------------------------------------------------------------- the self-check
def selftest():
    """A fake run of stand-in pictures: checks the page builds, every card is there, metadata is gone, a missing picture and a wrong hash are handled, no path leaks."""
    from PIL import ImageDraw, PngImagePlugin
    tmp = pathlib.Path(tempfile.mkdtemp(prefix="stand-in-"))
    checks = []

    def check(name, ok, why=""):
        checks.append(bool(ok))
        print(("PASS  " if ok else "FAIL  ") + name + ("" if ok else "  <- " + why))

    try:
        plan_path = ROOT / "screenshots" / "shots.json"
        plan = json.loads(plan_path.read_text(encoding="utf-8-sig"))
        run = tmp / "runs" / "20261214-120000"
        shots = run / "shots"
        (shots / "orig").mkdir(parents=True)
        recs, tsv = [], ["verdict\tphase\tcheck\tdetail"]
        for i, pl in enumerate(plan["shots"]):
            name = pathlib.Path(pl["file"]).name
            hero = pl["kind"] == "hero"
            w, h = (960, 540) if hero else (640 + 30 * i, 400 + 10 * i)
            im = Image.new("RGB", (w, h), (60 + i * 15, 90, 120))
            d = ImageDraw.Draw(im)
            d.rectangle([20, 20, w - 20, h - 20], outline=(230, 220, 160), width=4)
            d.text((40, 40), f"stand-in {name}", fill=(255, 255, 255))
            p = shots / name
            if name.endswith(".jpg"):
                ex = Image.Exif(); ex[0x010E] = "C:\\Users\\someone\\secret.txt"
                im.save(p, "JPEG", quality=88, exif=ex.tobytes())      # a JPEG that carries EXIF
            else:
                info = PngImagePlugin.PngInfo(); info.add_text("path", "C:\\Users\\someone")
                im.save(p, "PNG", pnginfo=info)                         # a PNG that carries a text chunk
            im.save(shots / "orig" / (p.stem + ".png"), "PNG")
            raw = p.read_bytes()
            recs.append({"file": pl["file"], "sha256": hashlib.sha256(raw).hexdigest(), "kind": pl["kind"], "covers": pl["covers"], "mod_version": "0.1.0", "game_version": "1.0.32",
                         "date": "2026-12-14", "resolution": "1920x1080", "method": "autotest", "rig": "tools/quest-autotest/run-autotest.ps1", "dll_sha256": "ab" * 32,
                         "encoding": "stand-in", "crop": [0, 0, 1920, 1080], "scale": 0.5, "original": "shots/orig/" + p.stem + ".png", "staging": "stand-in staging",
                         "frame_checks": [{"check": "a stand-in check", "ok": True, "soft": False, "seen": "seen"}, {"check": "a soft check", "ok": False, "soft": True, "seen": "may not be seen"}]})
            tsv.append(f"{'FAIL' if i == 3 else 'PASS'}\tS\tSH{i + 1:02d} {name} (claim)\tdetail {i + 1}")
        (shots / "shots-taken.json").write_text(json.dumps({"schema": 1, "run": run.name, "mod": "TestMod", "mod_version": "0.1.0", "game_version": "1.0.32", "dll_sha256": "ab" * 32,
                                                           "date": "2026-12-14", "shots": recs}), encoding="utf-8")
        (run / "results.tsv").write_text("\n".join(tsv) + "\n", encoding="utf-8")
        out = tmp / "review-shots-20261214-120000"
        rc = build(run, out, "", plan_path)
        check("the page is built from nine stand-in pictures (exit 0)", rc == 0 and (out / "index.html").exists(), f"exit {rc}")
        html = (out / "index.html").read_text(encoding="utf-8") if (out / "index.html").exists() else ""
        data = re.search(r'<script type="application/json" id="data">(.*?)</script>', html, re.S)
        cards = json.loads(data.group(1)) if data else []
        check("nine cards, numbered 01 to 09, in the plan's order", [c["no"] for c in cards] == [f"{i:02d}" for i in range(1, 10)], str([c.get("no") for c in cards]))
        check("every card has its claim, its facts, its machine checks and its autotest line", all(c["claim"] and c["facts"] and c["checks"] and c["result"] for c in cards))
        check("the FAIL line of shot 04 is on its card", cards and cards[3]["result"]["verdict"] == "FAIL" and "FAIL" in html)
        jpgs = sorted((out / "img").glob("*.jpg"))
        check("nine JPEGs on the page", len(jpgs) == 9, str(len(jpgs)))
        check("no JPEG on the page carries EXIF, XMP or a comment (the stand-ins did)", all(not jpeg_meta(f.read_bytes()) for f in jpgs))
        check("the stand-in JPEG and PNG did carry metadata at the start (the test has teeth)", jpeg_meta((shots / "01-pinned-quests-in-the-world.jpg").read_bytes()) and b"tEXt" in (shots / "02-hand-in-ready.png").read_bytes())
        check("each page picture decodes and keeps its size", all(Image.open(f).size == Image.open(shots / (f.stem + (".jpg" if f.stem[:2] in ("01", "04", "05") else ".png"))).size for f in jpgs))
        check("no private path or account name is in the page", not re.search(r"C:\\\\Users|someone|secret|stand-in-|AppData", html) and (os.environ.get("USERNAME", "zzzz") not in html))
        check("no template token is left", not re.findall(r"__[A-Z_]+__", html))
        check("README rules are said on the card (the stand-ins are not all inside them)", any("inside README v4 section 5" in json.dumps(c["facts"]) for c in cards))
        p = parse_check(out / "index.html")
        check("the page's script parses (node --check)" if shutil.which("node") else "the page's script parses: NOT ASSESSED, node is not installed", p.startswith("PASS") or p.startswith("NOT ASSESSED"), p)

        # a picture that was not taken, and a file that is not the record's
        (shots / "05-marked-object-hover.jpg").unlink()
        d2 = json.loads((shots / "shots-taken.json").read_text(encoding="utf-8"))
        d2["shots"][1]["sha256"] = "0" * 64
        (shots / "shots-taken.json").write_text(json.dumps(d2), encoding="utf-8")
        rc2 = build(run, tmp / "review-shots-x", "", plan_path)
        check("a record whose file is not the one hashed is REFUSED, never built (exit 1)", rc2 == 1)
        d2["shots"][1]["sha256"] = hashlib.sha256((shots / "02-hand-in-ready.png").read_bytes()).hexdigest()
        (shots / "shots-taken.json").write_text(json.dumps(d2), encoding="utf-8")
        rc3 = build(run, tmp / "review-shots-y", "", plan_path)
        html3 = (tmp / "review-shots-y" / "index.html").read_text(encoding="utf-8") if (tmp / "review-shots-y" / "index.html").exists() else ""
        check("a picture that is not in the run shows as not taken, with its buttons off, and the page still builds", rc3 == 0 and "Not taken in this run" in html3 or '"image": ""' in html3 or '"image":""' in html3, f"exit {rc3}")
        check("--url puts the published address in the page", build(run, tmp / "review-shots-z", "https://claude.ai/artifacts/test", plan_path) == 0 and "claude.ai/artifacts/test" in (tmp / "review-shots-z" / "index.html").read_text(encoding="utf-8"))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    n = sum(checks)
    print(f"\nself-check: {n} pass of {len(checks)} checks" + ("" if n == len(checks) else f", {len(checks) - n} FAILED"))
    return 0 if n == len(checks) else 1


def main(argv):
    if "--selftest" in argv:
        return selftest()
    if not argv or argv[0].startswith("--"):
        print(__doc__); return 2
    run = pathlib.Path(argv[0]).resolve()
    if not run.is_dir():
        print(f"shots-to-review: {run} is not a folder"); return 2
    url = argv[argv.index("--url") + 1] if "--url" in argv else ""
    out = pathlib.Path(argv[argv.index("--out") + 1]) if "--out" in argv else ROOT / f"review-shots-{run.name}"
    plan = argv[argv.index("--plan") + 1] if "--plan" in argv else str(ROOT / "screenshots" / "shots.json")
    return build(run, out, url, plan)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
