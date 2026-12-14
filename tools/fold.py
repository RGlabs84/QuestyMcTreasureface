#!/usr/bin/env python3
"""Hex fold script for QuestyMcTreasureface (copied 2026-12-13 from RebootyMcRealmface's tools/fold.py, which came from TortalPortal Lite's;
README schema v4.1; the version is ModInfo.cs's; the DLL is QuestMod.dll, the package is named QuestyMcTreasureface).

Builds and packages the local HexiumDist release archive.
Adheres strictly to the HexiumPublishing specification:
- Forward slashes only in zip entries (plugins/QuestMod.dll)
- Every entry stamped with the fold's own time (the owner, 2026-12-13: "The build time"), each fold recorded in RELEASE-FOLDS.tsv
- Verification of version consistency and DLL SHA256 matching
"""

import hashlib
import json
import pathlib
import re
import subprocess
import sys
import zipfile

# Every entry carries the time the fold started (the owner's ruling of 2026-12-13, "The build time"; libs-Tools
# HEXIUM-AND-THUNDERSTORE-PUBLISHING-FACTS.md, "A fixed zip stamp ..."; copied from TerroritySmellatory's tools/fold.py). BepInEx caches a
# plugin's metadata keyed on the DLL's path and write time, so a fixed 1980 stamp made an update in place run the new code under the old
# version's cached metadata (0.1.0 shipped with 1980 stamps; 0.1.1 is the first update). One time per fold, local, the odd second dropped.
# The zip that is tested is the zip that ships, never a refold. Each fold appends its time and hashes to RELEASE-FOLDS.tsv.
import time as _time
_t = _time.localtime()
FOLD_TIME = (_t.tm_year, _t.tm_mon, _t.tm_mday, _t.tm_hour, _t.tm_min, _t.tm_sec - _t.tm_sec % 2)
PACKAGE_FILES = ["manifest.json", "README.md", "CHANGELOG.md", "LICENSE.md", "icon.png"]   # LICENSE.md: MIT asks the notice to travel with every copy


def main() -> int:
    repo_root = pathlib.Path(__file__).resolve().parent.parent
    dist_dir = repo_root / "HexiumDist"
    manifest_path = dist_dir / "manifest.json"
    modinfo_path = repo_root / "ModInfo.cs"
    release_dll = repo_root / "bin" / "Release" / "net48" / "QuestMod.dll"
    staged_dll = dist_dir / "plugins" / "QuestMod.dll"

    print("=== Hex Fold: QuestyMcTreasureface ===")

    # 0. Forge the store README from README.src.md (README schema v3.1). Never edit HexiumDist/README.md.
    libs = next((p for p in (repo_root.parent / "libs-Tools", repo_root.parent.parent / "libs-Tools") if (p / "readme-forge").is_dir()), None)
    if libs is None:
        print("ERROR: libs-Tools/readme-forge not found beside this repo", file=sys.stderr)
        return 1
    forge = [sys.executable, "-I", "-X", "utf8", str(libs / "readme-forge" / "forge_readme.py"), str(repo_root / "README.src.md"),
             str(dist_dir / "README.md"), "--manifest", str(manifest_path), "--code-root", str(repo_root), "--schema", "4"]   # the source line says v4.1 (companion pictures); the forge reads it there
    if "--check-badges" in sys.argv:
        forge.append("--check-badges")
    # The changelog and the licence are kept at the repo's top; the package carries copies (2026-12-14: nothing copied them, and the
    # pack step refused a missing HexiumDist/CHANGELOG.md). Copied fresh on every fold, so the package never carries a stale one.
    for name in ("CHANGELOG.md", "LICENSE.md"):
        src = repo_root / name
        if not src.is_file():
            print(f"ERROR: {name} is missing at the repo's top", file=sys.stderr)
            return 1
        (dist_dir / name).write_bytes(src.read_bytes())
    print("[0/5] Forging README.md from README.src.md (schema 4)...")
    if subprocess.run(forge).returncode != 0:
        print("ERROR: the README did not forge - fix README.src.md", file=sys.stderr)
        return 1
    page = (dist_dir / "README.md").read_text(encoding="utf-8").splitlines()
    if page[:1] != ["<!-- README schema v3 -->"] or "<!-- README schema v4 -->" not in page[:3]:
        print("ERROR: README.md does not carry the v3 marker on line 1 and the v4 marker in lines 1 to 3", file=sys.stderr)
        return 1

    # 1. Read and verify version from manifest.json
    if not manifest_path.is_file():
        print(f"ERROR: Missing manifest at {manifest_path}", file=sys.stderr)
        return 1

    manifest_data = json.loads(manifest_path.read_text(encoding="utf-8"))
    ver = manifest_data.get("version_number", "").strip()
    if not ver:
        print("ERROR: manifest.json has no version_number", file=sys.stderr)
        return 1

    print(f"[1/5] Target version: v{ver}")

    # Check ModInfo.cs: the one place the name and version live (the DLL's BepInPlugin attribute reads them)
    info = modinfo_path.read_text(encoding="utf-8")
    m_ver = re.search(r'const string Version = "([^"]+)";', info)
    m_name = re.search(r'const string Name = "([^"]+)";', info)
    if not m_ver or m_ver.group(1) != ver:
        print(f"ERROR: ModInfo.cs Version ({m_ver.group(1) if m_ver else 'None'}) != {ver}", file=sys.stderr)
        return 1
    if not m_name or m_name.group(1) != manifest_data.get("name"):
        print(f"ERROR: ModInfo.cs Name ({m_name.group(1) if m_name else 'None'}) != manifest name {manifest_data.get('name')}", file=sys.stderr)
        return 1
    if any("peons" in d.lower() for d in manifest_data.get("dependencies", [])):
        print("ERROR: Peons & Peasants is recommended, not a dependency (the owner's Keep optional, PLAN.md milestone 4)", file=sys.stderr)
        return 1

    print("      Version consistency verified across all project files.")

    # 2. Stage DLL
    print("[2/5] Staging Release DLL...")
    if not release_dll.is_file():
        print(f"ERROR: Built DLL not found at {release_dll}. Run dotnet build -c Release first.", file=sys.stderr)
        return 1

    staged_dll.parent.mkdir(parents=True, exist_ok=True)
    dll_bytes = release_dll.read_bytes()
    if not staged_dll.is_file() or staged_dll.read_bytes() != dll_bytes:
        staged_dll.write_bytes(dll_bytes)
        print("      Copied built DLL to HexiumDist/plugins/QuestMod.dll")
    else:
        print("      HexiumDist/plugins/QuestMod.dll is already up to date.")

    dll_sha256 = hashlib.sha256(dll_bytes).hexdigest()
    print(f"      DLL SHA256: {dll_sha256}")

    # The matching PDB ships with every package (studio rule 2026-11-20), checked by libs-Tools/pdb_match.py.
    release_pdb = release_dll.with_suffix(".pdb")
    staged_pdb = staged_dll.with_suffix(".pdb")
    if not release_pdb.is_file():
        print(f"ERROR: Built PDB not found at {release_pdb}", file=sys.stderr)
        return 1
    staged_pdb.write_bytes(release_pdb.read_bytes())
    if subprocess.run([sys.executable, "-I", "-X", "utf8", str(libs / "pdb_match.py"), str(staged_dll)]).returncode != 0:
        print("ERROR: pdb_match.py: the PDB does not match the DLL, or it records a home path", file=sys.stderr)
        return 1

    # 3. Clean up superseded zip files
    print("[3/5] Cleaning superseded archives...")
    for old_zip in dist_dir.glob("QuestyMcTreasureface-v*.zip"):
        print(f"      Removing old archive: {old_zip.name}")
        old_zip.unlink()

    # 4. Pack the release zip
    zip_name = f"QuestyMcTreasureface-v{ver}.zip"   # one zip for Hexium AND Thunderstore
    zip_path = dist_dir / zip_name
    print(f"[4/5] Packing {zip_name}...")

    entries = []
    for fname in PACKAGE_FILES:
        fpath = dist_dir / fname
        if not fpath.is_file():
            print(f"ERROR: Missing package file: {fpath}", file=sys.stderr)
            return 1
        entries.append((fname, fpath))
    entries.append(("plugins/QuestMod.dll", staged_dll))
    entries.append(("plugins/QuestMod.pdb", staged_pdb))

    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
        for arcname, fpath in entries:
            assert "\\" not in arcname, f"Backslash detected in arcname: {arcname}"
            info = zipfile.ZipInfo(arcname, date_time=FOLD_TIME)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            zf.writestr(info, fpath.read_bytes())

    stamp = "%04d-%02d-%02d %02d:%02d:%02d local" % FOLD_TIME
    zip_sha = hashlib.sha256(zip_path.read_bytes()).hexdigest()
    dll_sha = hashlib.sha256(staged_dll.read_bytes()).hexdigest()
    print(f"      Wrote {len(entries)} entries, every entry stamped {stamp}; zip sha256 {zip_sha}")
    rec = repo_root / "RELEASE-FOLDS.tsv"
    new_rec = not rec.exists()
    with open(rec, "a", encoding="utf-8", newline="\n") as f:
        if new_rec:
            f.write("# folded_at\tversion\tzip\tbytes\tzip_sha256\tdll_sha256  (tools/fold.py appends one row per fold; owner, 2026-12-13)\n")
        f.write(f"{stamp}\t{ver}\t{zip_name}\t{zip_path.stat().st_size}\t{zip_sha}\t{dll_sha}\n")

    # 5. Verify packed zip
    print(f"[5/5] Verifying archive {zip_name}...")
    with zipfile.ZipFile(zip_path, "r") as zf:
        namelist = zf.namelist()
        for name in namelist:
            if "\\" in name:
                print(f"ERROR: Backslash in zip entry: {name}", file=sys.stderr)
                return 1

        if "plugins/QuestMod.dll" not in namelist:
            print("ERROR: plugins/QuestMod.dll missing from archive!", file=sys.stderr)
            return 1

        packed_dll_bytes = zf.read("plugins/QuestMod.dll")
        packed_sha256 = hashlib.sha256(packed_dll_bytes).hexdigest()
        if packed_sha256 != dll_sha256:
            print(f"ERROR: Packed DLL SHA256 mismatch! {packed_sha256} != {dll_sha256}", file=sys.stderr)
            return 1

        zip_size = zip_path.stat().st_size
        print(f"      Verified {len(namelist)} entries. Size: {zip_size:,} bytes.")
        print(f"      Packed DLL hash matches bin/Release ({packed_sha256[:16]}...)")

    print(f"\nHex fold complete: {zip_path}")
    print("Nothing was published. hex web is a separate, explicit step.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
