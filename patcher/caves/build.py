"""Assembles the patcher's code caves and prints the bytes its patch file carries (StereographicPatch.cs for Stereographic.asm).

    python patcher/caves/build.py [file.asm ...]    (mise run caves)

Needs MASM (ml.exe) from the Visual Studio C++ build tools, found with vswhere like
toolbar/plugin/build.ps1. Refuses a cave that needs relocations: the patch section has none, so every
address must be reached relative to the code. Prints each public label's offset, for the jumps
that enter the cave.
"""

import os
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent


def find_ml() -> Path:
    vswhere = Path(os.environ["ProgramFiles(x86)"]) / "Microsoft Visual Studio/Installer/vswhere.exe"
    vs = subprocess.run(
        [vswhere, "-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64",
         "-property", "installationPath"],
        capture_output=True, text=True, check=True).stdout.strip()
    if not vs:
        sys.exit("Visual Studio C++ build tools not found.")
    candidates = sorted(Path(vs, "VC/Tools/MSVC").glob("*/bin/Hostx64/x86/ml.exe"))
    if not candidates:
        sys.exit(f"ml.exe not found under {vs}.")
    return candidates[-1]


def code_and_labels(obj: bytes) -> tuple[bytes, dict[str, int]]:
    _, sections, _, symbols_at, symbol_count, optional_size, _ = struct.unpack_from("<HHIIIHH", obj, 0)
    table = 20 + optional_size
    code_index, code = None, b""
    for i in range(sections):
        name, _, _, raw_size, raw_at, _, _, relocations, _, flags = struct.unpack_from("<8sIIIIIIHHI", obj, table + 40 * i)
        if not flags & 0x20:  # IMAGE_SCN_CNT_CODE
            continue
        if code_index is not None:
            sys.exit("More than one code section.")
        if relocations:
            sys.exit(f"{name.rstrip(b'\0').decode()} needs {relocations} relocation(s); reach the address relative to the code.")
        code_index, code = i + 1, obj[raw_at:raw_at + raw_size]
    if code_index is None:
        sys.exit("No code section.")

    strings_at = symbols_at + 18 * symbol_count
    labels, i = {}, 0
    while i < symbol_count:
        raw_name, value, section, _, storage, aux = struct.unpack_from("<8sIhHBB", obj, symbols_at + 18 * i)
        if section == code_index and storage == 2:  # IMAGE_SYM_CLASS_EXTERNAL
            if raw_name[:4] == b"\0\0\0\0":
                offset = struct.unpack_from("<I", raw_name, 4)[0]
                name = obj[strings_at + offset:obj.index(b"\0", strings_at + offset)].decode()
            else:
                name = raw_name.rstrip(b"\0").decode()
            labels[name.lstrip("_")] = value
        i += 1 + aux
    return code, labels


def assemble(ml: Path, source: Path) -> None:
    with tempfile.TemporaryDirectory(prefix="EWCaves-") as temp:
        obj = Path(temp, source.stem + ".obj")
        result = subprocess.run([ml, "/nologo", "/c", "/coff", f"/Fo{obj}", source], capture_output=True, text=True, cwd=temp)
        if result.returncode:
            sys.exit(result.stdout + result.stderr)
        code, labels = code_and_labels(obj.read_bytes())
    print(f"{source.name}: {len(code)} (0x{len(code):X}) bytes")
    for name, offset in sorted(labels.items(), key=lambda item: item[1]):
        print(f"  {name} at +0x{offset:X}")
    print(code.hex().upper())


def main() -> None:
    sources = [Path(a) for a in sys.argv[1:]] or sorted(HERE.glob("*.asm"))
    ml = find_ml()
    for source in sources:
        assemble(ml, source)


if __name__ == "__main__":
    main()
