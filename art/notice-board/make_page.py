"""Build the notice board's shapes review page from the studio's review kit (libs-Tools/review-kit).

    python -I make_page.py <renders dir under preview/> <review name under review/> [--url <published page address>]

The kit's review-template.html keeps its buttons, its saved layout (collection "picks", one document per take) and its
script; only the layout changes: the three takes stand in one row, with a lineup band above them and a close view under
each sheet. Reads notes-<review name>.json beside this file for what each card and the page say. JPEG quality 86, metadata stripped
(the kit's own make_review.py does both).
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
KIT = os.path.join(HERE, "..", "..", "..", "libs-Tools", "review-kit")
sys.dont_write_bytecode = True
sys.path.append(KIT)
import make_review as mr  # noqa: E402

KEY = "notice-board"


def swap(s, old, new, count=1):
    assert s.count(old) == count, (s.count(old), old[:70])
    return s.replace(old, new)


def main(argv):
    src = os.path.join(HERE, "preview", argv[0])
    dst = os.path.join(HERE, "review", argv[1])
    url = argv[argv.index("--url") + 1] if "--url" in argv else ""
    img = os.path.join(dst, "img")
    os.makedirs(img, exist_ok=True)
    notes = json.load(open(os.path.join(HERE, f"notes-{argv[1]}.json"), encoding="utf-8"))
    key = notes.get("key", KEY)
    bands = notes.get("bands") or [
        {"h": "Beside the war camp", "parts": [[notes.get("lineup", ""), "lineup", "wide"], [notes.get("far", ""), "far20", "far"]]}]
    pairs = []
    for tag, seed in (("A", 11), ("B", 23), ("C", 37)):
        pairs.append((os.path.join(src, f"{notes.get('sheet', 'sheet')}_{tag}.png"), os.path.join(img, f"{key}-s{seed}.jpg")))
        pairs.append((os.path.join(src, f"close_{tag}.png"), os.path.join(img, f"{key}-s{seed}-close.jpg")))
    for name in [p[1] for b in bands for p in b["parts"]]:
        pairs.append((os.path.join(src, name + ".png"), os.path.join(img, name + ".jpg")))
    mr.HERE = HERE
    mr.to_jpeg(pairs)
    mr.strip_jpeg_meta(img)

    s = open(os.path.join(KIT, "review-template.html"), encoding="utf-8").read()
    s = swap(s, "__TITLE__", mr.esc(notes["title"]), s.count("__TITLE__"))
    s = swap(s, "__SEARCH__", mr.esc("Shape review of a notice board: three takes with Pick, Reject and Change buttons and a note box."))
    # the ask and the spec line replace the template's sentence about generated takes
    start, end = s.index('  <p class="lede">'), s.index('  <div class="tally"')
    s = s[:start] + (f'  <p class="lede">{mr.esc(notes["ask"])}</p>\n  <p class="spec">{mr.esc(notes["spec"])}</p>\n'
                     f'  <p class="shape">{notes["shape_only"]}</p>\n') + s[end:]
    band = ""
    for b in bands:
        band += f'<section class="band lineup">\n <h2>{mr.esc(b["h"])}</h2>\n'
        for text, name, cls in b["parts"]:
            pic = f'<img class="{cls}" src="img/{name}.jpg" alt="{mr.esc(b["h"])}">'
            band += f' <p class="desc">{mr.esc(text)}</p>\n ' + (f'<div class="farwrap">{pic}</div>' if cls == "far" else pic) + "\n"
        band += "</section>\n"
    s = swap(s, '<main id="realms"></main>', band + '<main id="realms"></main>')
    s = swap(s, "__FOOT__ Generated pictures; prompts shown under each subject.",
             f'{mr.esc(notes["foot"])}')
    s = swap(s, "</style>", """.band{max-width:1900px;padding-left:max(2vw,14px);padding-right:max(2vw,14px)}
.spec{max-width:120ch;margin:.7em 0 0;font-weight:600}
.shape{max-width:100ch;margin:.5em 0 0;color:var(--mute)}
.lineup{border-top:1px solid var(--line)}
.wide{display:block;width:100%;height:auto;border:1px solid var(--line);border-radius:6px;cursor:zoom-in}
.farwrap{overflow-x:auto}.far{display:block;width:1260px;max-width:none;height:auto;border:1px solid var(--line);border-radius:6px}
.strip{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:16px;overflow:visible;align-items:start}
.plate{flex:none}
.plate img.close{border-top:1px solid var(--line)}
.plate h3{margin:0;font:700 22px/1.15 "Cormorant Garamond",Georgia,serif}
.plate ul{margin:0;padding-left:18px;font-size:15px;color:var(--mute)}
.plate .facts{font-size:14px;color:var(--mute)}
.nav,details{display:none}
@media(max-width:900px){.strip{grid-template-columns:minmax(0,1fr)}}
</style>""")
    s = swap(s, '<img src="img/${key}.jpg" alt="${esc(name)} take ${id}" loading="lazy" data-key="${key}">',
             '<img src="img/${key}.jpg" alt="Take ${LET[i]}: the sheet of views" data-key="${key}">'
             '<img class="close" src="img/${key}-close.jpg" alt="Take ${LET[i]} seen from where a player reads it" data-key="${key}">')
    s = swap(s, '<div class="meta"><div class="id">Take ${id} <span class="note">seed ${s}</span></div>',
             '<div class="meta"><h3>Take ${LET[i]}: ${esc(CARDS[i].title)}</h3><div class="facts">${esc(CARDS[i].facts)} · seed ${s}</div>'
             '<ul>${CARDS[i].points.map(t=>`<li>${esc(t)}</li>`).join("")}</ul>')
    s = swap(s, "const SEEDS=[11,23,37], LET=[\"A\",\"B\",\"C\"];",
             "const SEEDS=[11,23,37], LET=[\"A\",\"B\",\"C\"];\nconst CARDS=" + mr.js(notes["cards"]) + ";")
    s = swap(s, "const id=`${ri+1}${LET[i]}`", "const id=`${LET[i]}`")
    s = swap(s, 'e.target.closest(".plate img")', 'e.target.closest(".plate img,.wide")')
    s = swap(s, "<header><h2>${ri+1}. ${esc(name)}</h2><span class=\"slot\">${esc(slot)}</span></header>",
             "<header><h2>${esc(name)}</h2><span class=\"slot\">${esc(slot)}</span></header>")
    s = swap(s, "__SUBJECTS__", mr.js([[key, notes.get("takes_heading", "The three takes"), "Click a picture to see it large", ""]]))
    s = swap(s, "__PROMPTS__", "{}")
    s = swap(s, "__TOTAL__", "3", s.count("__TOTAL__"))
    s = swap(s, "__PAGE_URL__", mr.js(url))
    open(os.path.join(dst, "index.html"), "w", encoding="utf-8", newline="\n").write(s)
    sizes = {f: os.path.getsize(os.path.join(img, f)) // 1024 for f in sorted(os.listdir(img))}
    print("make_page:", dst, sizes)


if __name__ == "__main__":
    main(sys.argv[1:])
