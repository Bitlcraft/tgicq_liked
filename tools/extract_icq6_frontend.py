"""Extract all ICQ 6 frontend assets (Boxely UI, themes, scripts, BART, packages, sounds, config, PE resources)."""

from __future__ import annotations

import json
import pathlib
import shutil
import struct
import subprocess
import zipfile
from typing import Dict, List, Tuple

SRC = pathlib.Path(r"C:\Users\croow\Documents\1Project_Coding\tgicq_liked\icq\ICQ6")
DST = pathlib.Path(r"C:\Users\croow\Documents\1Project_Coding\tgicq_liked\frontend")

RT_NAMES = {
    1: "CURSOR",
    2: "BITMAP",
    3: "ICON",
    4: "MENU",
    5: "DIALOG",
    6: "STRING",
    10: "RCDATA",
    12: "GROUP_CURSOR",
    14: "GROUP_ICON",
    16: "VERSION",
    23: "HTML",
    24: "MANIFEST",
}


def copy_tree(src: pathlib.Path, dst: pathlib.Path, skip_names: Tuple[str, ...] = ("Thumbs.db",)) -> int:
    count = 0
    for p in src.rglob("*"):
        if p.is_file() and p.name not in skip_names:
            rel = p.relative_to(src)
            target = dst / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(p, target)
            count += 1
    return count


def decode_hex_name(name: str) -> str:
    try:
        raw = bytes.fromhex(name)
        decoded = raw.decode("ascii")
        if all(32 <= ord(c) < 127 and c not in r'\/:*?"<>|' for c in decoded):
            return decoded
    except Exception:
        pass
    return name


def extract_bart(bart_src: pathlib.Path, bart_dst: pathlib.Path) -> Dict[str, int]:
    stats = {"zip_packs": 0, "zip_files": 0, "gifs": 0, "other": 0}
    for p in sorted(bart_src.rglob("*")):
        if not p.is_file():
            continue
        rel_dir = p.parent.relative_to(bart_src)
        decoded = decode_hex_name(p.name)
        data = p.read_bytes()
        if data[:4] == b"PK\x03\x04":
            out_dir = bart_dst / rel_dir / decoded
            out_dir.mkdir(parents=True, exist_ok=True)
            with zipfile.ZipFile(p) as zf:
                zf.extractall(out_dir)
                stats["zip_packs"] += 1
                stats["zip_files"] += len(zf.namelist())
        elif data[:6] in (b"GIF89a", b"GIF87a"):
            out_file = bart_dst / rel_dir / f"{decoded}.gif"
            out_file.parent.mkdir(parents=True, exist_ok=True)
            out_file.write_bytes(data)
            stats["gifs"] += 1
        elif data[:8] == b"\x89PNG\r\n\x1a\n":
            out_file = bart_dst / rel_dir / f"{decoded}.png"
            out_file.parent.mkdir(parents=True, exist_ok=True)
            out_file.write_bytes(data)
            stats["other"] += 1
        else:
            out_file = bart_dst / rel_dir / decoded
            out_file.parent.mkdir(parents=True, exist_ok=True)
            out_file.write_bytes(data)
            stats["other"] += 1
    return stats


def parse_pe_resources(pe_path: pathlib.Path) -> Dict[str, Dict[object, bytes]]:
    d = pe_path.read_bytes()
    if d[:2] != b"MZ":
        return {}
    pe = struct.unpack("<I", d[0x3C:0x40])[0]
    if d[pe : pe + 4] != b"PE\x00\x00":
        return {}
    num_sec = struct.unpack("<H", d[pe + 6 : pe + 8])[0]
    opt_sz = struct.unpack("<H", d[pe + 20 : pe + 22])[0]
    opt_off = pe + 24
    magic = struct.unpack("<H", d[opt_off : opt_off + 2])[0]
    dd_off = opt_off + (96 if magic == 0x10B else 112)
    rsrc_rva, _ = struct.unpack("<II", d[dd_off + 16 : dd_off + 24])
    if rsrc_rva == 0:
        return {}
    sec_off = opt_off + opt_sz
    secs = []
    for i in range(num_sec):
        s = d[sec_off + i * 40 : sec_off + (i + 1) * 40]
        vsize, va, rsize, roff = struct.unpack("<IIII", s[8:24])
        secs.append((va, vsize, roff, rsize))

    def rva_to_raw(rva: int):
        for va, vsize, roff, rsize in secs:
            if va <= rva < va + max(vsize, rsize):
                return roff + (rva - va)
        return None

    rsrc_base = rva_to_raw(rsrc_rva)
    if rsrc_base is None:
        return {}

    def read_name(val: int):
        if val & 0x80000000:
            p = rsrc_base + (val & 0x7FFFFFFF)
            ln = struct.unpack("<H", d[p : p + 2])[0]
            return d[p + 2 : p + 2 + ln * 2].decode("utf-16-le", "replace")
        return val

    def walk_dir(dir_off: int):
        n_named, n_id = struct.unpack("<HH", d[dir_off + 12 : dir_off + 16])
        pos = dir_off + 16
        out = []
        for _ in range(n_named + n_id):
            k, v = struct.unpack("<II", d[pos : pos + 8])
            pos += 8
            out.append((read_name(k), v))
        return out

    tree: Dict[str, Dict[object, bytes]] = {}
    for t_key, t_sub in walk_dir(rsrc_base):
        t_name = RT_NAMES.get(t_key, str(t_key)) if isinstance(t_key, int) else t_key
        if not (t_sub & 0x80000000):
            continue
        bucket = tree.setdefault(t_name, {})
        for n_key, n_sub in walk_dir(rsrc_base + (t_sub & 0x7FFFFFFF)):
            if not (n_sub & 0x80000000):
                continue
            for _, l_data in walk_dir(rsrc_base + (n_sub & 0x7FFFFFFF)):
                if l_data & 0x80000000:
                    continue
                de_off = rsrc_base + l_data
                data_rva, data_sz, _, _ = struct.unpack("<IIII", d[de_off : de_off + 16])
                raw = rva_to_raw(data_rva)
                if raw is not None and n_key not in bucket:
                    bucket[n_key] = d[raw : raw + data_sz]
    return tree


def dib_to_bmp(dib: bytes) -> bytes:
    bi_size = struct.unpack("<I", dib[:4])[0]
    if bi_size == 12:
        bit_count = struct.unpack("<H", dib[10:12])[0]
        clr_used = 0
        pal_entry_sz = 3
    else:
        bit_count = struct.unpack("<H", dib[14:16])[0]
        clr_used = struct.unpack("<I", dib[32:36])[0]
        pal_entry_sz = 4
    num_colors = clr_used if clr_used else ((1 << bit_count) if bit_count <= 8 else 0)
    off_bits = 14 + bi_size + num_colors * pal_entry_sz
    file_hdr = struct.pack("<2sIHHI", b"BM", 14 + len(dib), 0, 0, off_bits)
    return file_hdr + dib


def build_ico(grp_blob: bytes, raw_icons: Dict[object, bytes], is_cursor: bool = False) -> bytes:
    reserved, res_type, count = struct.unpack("<HHH", grp_blob[:6])
    entries = []
    blobs = []
    pos = 6
    for _ in range(count):
        if pos + 14 > len(grp_blob):
            break
        entry = grp_blob[pos : pos + 14]
        pos += 14
        w, h, color_cnt, rsvd, planes_or_x, bpp_or_y, bytes_in_res, icon_id = struct.unpack(
            "<BBBBHHIH", entry
        )
        blob = raw_icons.get(icon_id)
        if not blob:
            continue
        if is_cursor and len(blob) >= 4:
            hot_x, hot_y = struct.unpack("<HH", blob[:4])
            blob = blob[4:]
            planes_or_x, bpp_or_y = hot_x, hot_y
            # Cursor header in group encodes w=width, h=2*height in single byte pair? Keep raw or DIB width
            w_dib, h_dib = struct.unpack("<II", blob[4:12]) if len(blob) >= 12 else (w, h)
            w = w_dib if w_dib < 256 else 0
            h = (h_dib // 2) if (h_dib // 2) < 256 else 0
            color_cnt = 0
        entries.append((w, h, color_cnt, 0, planes_or_x, bpp_or_y, len(blob)))
        blobs.append(blob)

    header = struct.pack("<HHH", 0, 2 if is_cursor else 1, len(entries))
    offset = 6 + 16 * len(entries)
    dir_bytes = bytearray()
    for w, h, cc, rs, px, py, sz in entries:
        dir_bytes.extend(struct.pack("<BBBBHHII", w, h, cc, rs, px, py, sz, offset))
        offset += sz
    return header + bytes(dir_bytes) + b"".join(blobs)


def decode_string_table(strings_bucket: Dict[object, bytes]) -> List[str]:
    lines = []
    for block_id, blob in sorted(strings_bucket.items(), key=lambda x: str(x[0])):
        if not isinstance(block_id, int):
            continue
        pos = 0
        for idx in range(16):
            if pos + 2 > len(blob):
                break
            slen = struct.unpack("<H", blob[pos : pos + 2])[0]
            pos += 2
            text = blob[pos : pos + slen * 2].decode("utf-16-le", "replace")
            pos += slen * 2
            if text:
                sid = (block_id - 1) * 16 + idx
                lines.append(f"{sid}: {text}")
    return lines


def extract_pe_all(base: pathlib.Path, out_root: pathlib.Path) -> Dict[str, dict]:
    targets = [
        "ICQ.exe",
        "ICQDevilImg.ocx",
        "IcqUpdater.exe",
        "AOLSvcMgr.dll",
        "pb_videoconf.dll",
        "SSCE5532.dll",
        "MCrashReport.dll",
        "services/boxelyRenderer/VER2_5_5_1/boxelyrenderer.dll",
    ]
    summary = {}
    for rel_str in targets:
        p = base / rel_str
        if not p.exists():
            continue
        tree = parse_pe_resources(p)
        mod_dir = out_root / p.stem
        counts: Dict[str, int] = {}

        if "GROUP_ICON" in tree and "ICON" in tree:
            ico_dir = mod_dir / "icons"
            ico_dir.mkdir(parents=True, exist_ok=True)
            for name, grp in tree["GROUP_ICON"].items():
                ico_bytes = build_ico(grp, tree["ICON"], is_cursor=False)
                if ico_bytes:
                    (ico_dir / f"{name}.ico").write_bytes(ico_bytes)
                    counts["icons"] = counts.get("icons", 0) + 1

        if "GROUP_CURSOR" in tree and "CURSOR" in tree:
            cur_dir = mod_dir / "cursors"
            cur_dir.mkdir(parents=True, exist_ok=True)
            for name, grp in tree["GROUP_CURSOR"].items():
                cur_bytes = build_ico(grp, tree["CURSOR"], is_cursor=True)
                if cur_bytes:
                    (cur_dir / f"{name}.cur").write_bytes(cur_bytes)
                    counts["cursors"] = counts.get("cursors", 0) + 1

        if "BITMAP" in tree:
            bmp_dir = mod_dir / "bitmaps"
            bmp_dir.mkdir(parents=True, exist_ok=True)
            for name, dib in tree["BITMAP"].items():
                (bmp_dir / f"{name}.bmp").write_bytes(dib_to_bmp(dib))
                counts["bitmaps"] = counts.get("bitmaps", 0) + 1

        if "STRING" in tree:
            lines = decode_string_table(tree["STRING"])
            if lines:
                mod_dir.mkdir(parents=True, exist_ok=True)
                (mod_dir / "strings.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
                counts["strings"] = len(lines)

        if "MODEL" in tree:
            mdl_dir = mod_dir / "models"
            mdl_dir.mkdir(parents=True, exist_ok=True)
            for name, blob in tree["MODEL"].items():
                (mdl_dir / f"{name}.obj").write_bytes(blob)
                counts["models"] = counts.get("models", 0) + 1

        if counts:
            summary[rel_str] = counts
    return summary


def main() -> None:
    if DST.exists():
        shutil.rmtree(DST)
    DST.mkdir(parents=True, exist_ok=True)

    manifest = {}
    manifest["icqApp_files"] = copy_tree(SRC / "services" / "icqApp" / "ver1", DST / "icqApp")
    manifest["boxelyToolkit_files"] = copy_tree(
        SRC / "services" / "boxelyToolkit" / "VER2_5_5_1", DST / "boxelyToolkit"
    )
    manifest["boxelyRenderer_meta"] = copy_tree(
        SRC / "services" / "boxelyRenderer" / "VER2_5_5_1" / "resources",
        DST / "boxelyRenderer" / "resources",
    )
    shutil.copy2(
        SRC / "services" / "boxelyRenderer" / "VER2_5_5_1" / "serviceManifest.xml",
        DST / "boxelyRenderer" / "serviceManifest.xml",
    )
    manifest["icqXtraz_files"] = copy_tree(SRC / "services" / "icqXtraz" / "ver1", DST / "icqXtraz")
    shutil.copy2(
        SRC / "services" / "urlData" / "ver1_5_2_1" / "serviceManifest.xml",
        DST / "urlData_serviceManifest.xml",
    )

    manifest["bart"] = extract_bart(SRC / "bart", DST / "bart")
    manifest["packages_raw_files"] = copy_tree(SRC / "Packages", DST / "packages")
    if (SRC / "Packages" / "kolobok" / "bart").exists():
        manifest["packages_kolobok_bart"] = extract_bart(
            SRC / "Packages" / "kolobok" / "bart", DST / "packages" / "kolobok" / "bart_unpacked"
        )

    manifest["sounds_files"] = copy_tree(SRC / "sounds", DST / "sounds")
    manifest["config_files"] = copy_tree(SRC / "ConfigFiles", DST / "config")

    # Extract 7z archives inside config (skip gracefully if AES password-protected)
    manifest["config_7z"] = {}
    for archive_name in ("TopSearches.7z", "TopSearchesDe.7z"):
        arc = DST / "config" / archive_name
        if arc.exists():
            out_dir = DST / "config" / arc.stem
            out_dir.mkdir(parents=True, exist_ok=True)
            res = subprocess.run(
                ["7z", "x", "-y", "-p", f"-o{out_dir}", str(arc)],
                stdin=subprocess.DEVNULL,
                stdout=subprocess.PIPE,
                stderr=subprocess.STDOUT,
                text=True,
            )
            extracted = [str(p.relative_to(out_dir)) for p in out_dir.rglob("*") if p.is_file()]
            if res.returncode == 0 and extracted:
                manifest["config_7z"][archive_name] = {"status": "extracted", "files": extracted}
            else:
                shutil.rmtree(out_dir, ignore_errors=True)
                manifest["config_7z"][archive_name] = {
                    "status": "encrypted_7zAES_skipped",
                    "exit_code": res.returncode,
                }

    manifest["pe_resources"] = extract_pe_all(SRC, DST / "pe_resources")

    (DST / "MANIFEST.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(manifest, indent=2, ensure_ascii=False))


if __name__ == "__main__":
    main()
