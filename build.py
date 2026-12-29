"""Build the SEAF Factions runtime from local, separately supplied references."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent
MOD = ROOT / "Mod"
DLL = "SEAF.Faction.dll"
# Reproduce the original compiler input order after consolidating the source tree.
SOURCES = (
    "Shared/FieldDuties.cs",
    "Shared/Outfitter.cs",
    "Shared/Bootstrap.cs",
    "Shared/FieldIssue.cs",
    "CE/IssueCE.cs",
    "Shared/CivilWar.cs",
    "Shared/ManagedDemocracy.cs",
    "Shared/Quartermaster.cs",
    "CE/QuartermasterSupply.cs",
)
GAME_ASSEMBLIES = {
    "mscorlib", "netstandard", "Assembly-CSharp", "UnityStubs", "Waylith",
    "Waylith.UnityCompat", "Microsoft.CSharp",
}


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def location(name):
    value = os.environ.get(name)
    if not value:
        raise ValueError(f"Set {name} as described in README.md")
    return Path(value).expanduser().resolve()


def compiler(preferred, strict):
    if not shutil.which("dotnet"):
        raise ValueError("Install a .NET SDK and add dotnet to PATH")
    listing = subprocess.check_output(["dotnet", "--list-sdks"], text=True)
    sdks = {}
    for line in listing.splitlines():
        match = re.fullmatch(r"(\d+\.\d+\.\d+) \[(.+)\]", line.strip())
        if match and int(match[1].split(".")[0]) >= 6:
            sdks[match[1]] = Path(match[2]) / match[1] / "Roslyn/bincore/csc.dll"
    if preferred not in sdks and (strict or not sdks):
        raise ValueError(f"Install the reference .NET SDK {preferred} for this build")
    chosen = preferred if preferred in sdks else max(sdks, key=lambda v: tuple(map(int, v.split("."))))
    print(f"Roslyn from .NET SDK {chosen}", flush=True)
    return sdks[chosen]


def references(ce, info, strict):
    game = location("RIMWORLD17")
    refs = sorted((p for p in game.glob("*.dll")
                   if not p.name.endswith(".Native.dll")
                   and (p.stem in GAME_ASSEMBLIES or p.name.startswith(("System.", "Brutal.Core.")))),
                  key=lambda p: p.name.lower())
    missing = {n + ".dll" for n in GAME_ASSEMBLIES} - {p.name for p in refs}
    if missing:
        raise ValueError("Missing RimWorld references: " + ", ".join(sorted(missing)))
    refs.append(location("HARMONY17"))
    if ce:
        lite = location("LITE17")
        refs += [lite / "Common/Assemblies/SEAFHD2.Core.dll",
                 lite / "CE/Assemblies/SEAFHD2.CE.dll",
                 location("CE17") / "Assemblies/CombatExtended.dll"]
    for path in refs:
        if not path.is_file():
            raise ValueError(f"Missing reference: {path}")
    if strict:
        by_name = {p.name: p for p in refs}
        for name, expected in info["references"].items():
            if name in by_name:
                if sha256(by_name[name]) != expected:
                    raise ValueError(f"Reference differs from the recorded build: {name}")
            elif ce or name in ("0Harmony.dll", "Assembly-CSharp.dll", "UnityStubs.dll"):
                raise ValueError(f"Missing reference: {name}")
    return refs


def check_sources(info, package):
    sources = {p.relative_to(ROOT / "Source").as_posix() for p in (ROOT / "Source").rglob("*.cs")}
    if sources != set(SOURCES):
        raise ValueError(f"Review the C# source list: {sorted(sources ^ set(SOURCES))}")
    about = ET.parse(MOD / "About/About.xml")
    for tag, key in [("name", "name"), ("packageId", "packageId"), ("modVersion", "version")]:
        if about.findtext(tag) != info[key]:
            raise ValueError(f"{tag} differs between About.xml and build-info.json")
    bootstrap = (ROOT / "Source/Shared/Bootstrap.cs").read_text(encoding="utf-8-sig")
    # Art-only updates change modVersion while retaining the verified runtime.
    if f'AssemblyVersion("{info["assemblyVersion"]}")' not in bootstrap:
        raise ValueError("Assembly version differs from build-info.json")
    xml = {p.relative_to(MOD) for p in MOD.rglob("*.xml")}
    if package and xml != {p.relative_to(package) for p in package.rglob("*.xml")}:
        raise ValueError("XML file list differs from the supplied package")
    for rel in sorted(xml):
        ET.parse(MOD / rel)
        if package and (MOD / rel).read_bytes() != (package / rel).read_bytes():
            raise ValueError(f"Package XML differs: {rel}")
    print(f'{info["name"]} {info["version"]} {info["channel"]} | {len(xml)} XML files', flush=True)


def check_payload(package, info):
    files = {p.relative_to(package).as_posix(): sha256(p)
             for p in package.rglob("*") if p.is_file()}
    encoded = json.dumps(files, sort_keys=True, separators=(",", ":")).encode()
    if hashlib.sha256(encoded).hexdigest() != info["payload"]:
        raise ValueError("Package contents differ from the recorded distribution")
    print(f"All {len(files)} packaged files match the recorded distribution.", flush=True)


def compile_backend(backend, csc, info, args, temp):
    ce = backend == "CE"
    refs = references(ce, info, args.verify)
    sources = [ROOT / "Source" / s for s in SOURCES if ce or s.startswith("Shared/")]
    out = temp / backend / "Assemblies" / DLL
    out.parent.mkdir(parents=True)
    flags = ["-nostdlib+", "-nologo", "-target:library", "-langversion:10",
             "-parallel-", "-optimize+", "-deterministic+", "-define:RIMWORLD_1_7",
             f"-pathmap:{ROOT}=/Faction", f"-out:{out}"]
    if ce:
        flags.append("-define:LITE_CE")
    flags += [f"-r:{p}" for p in refs] + [str(p) for p in sources]
    # Use a response file to support long reference lists and spaces in paths.
    rsp = temp / f"{backend}.rsp"
    rsp.write_text("".join(f'"{flag}"\n' for flag in flags), encoding="utf-8-sig")
    subprocess.run(["dotnet", str(csc), "-noconfig", "@" + str(rsp)], cwd=ROOT, check=True)
    digest = sha256(out)
    print(f"{backend} SHA-256 {digest}", flush=True)
    if args.verify and digest != info["assemblies"][backend]:
        raise ValueError(f"{backend} differs from the recorded assembly")
    if args.compare and out.read_bytes() != (args.compare / out.relative_to(temp)).read_bytes():
        raise ValueError(f"{backend} differs from the supplied package")
    return out


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--backend", choices=("both", "vanilla", "ce"), default="both")
    parser.add_argument("--verify", action="store_true", help="Require recorded SDK, reference and DLL hashes")
    parser.add_argument("--compare", type=Path, metavar="MOD_DIR", help="Compare XML and built DLLs to a package")
    args = parser.parse_args()
    info = json.loads((ROOT / "build-info.json").read_text(encoding="utf-8"))
    check_sources(info, args.compare)
    if args.verify and args.compare:
        check_payload(args.compare, info)
    csc = compiler(info["sdk"], args.verify)
    backends = {"both": ("Vanilla", "CE"), "ce": ("CE",), "vanilla": ("Vanilla",)}
    with tempfile.TemporaryDirectory(prefix="seaf-factions-") as work:
        temp = Path(work)
        outputs = [compile_backend(b, csc, info, args, temp) for b in backends[args.backend]]
        for output in outputs:
            dest = ROOT / "Build" / output.relative_to(temp)
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(output, dest)
            print(f"Wrote {dest.relative_to(ROOT)}")
    if args.verify:
        print("Recorded SDK, reference and assembly checks passed.")
    if args.compare:
        print("Package XML and selected assemblies match byte for byte.")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, ET.ParseError, subprocess.CalledProcessError) as error:
        sys.exit(f"Build failed: {error}")
