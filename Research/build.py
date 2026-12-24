"""Reconstruct or compile the isolated server sources from a full Git checkout."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import zipfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
OUT = HERE / "out"
BASE = "773f346a1bb4a0bc0b5ba505e8ae15c3ca9fb06c"
RATE_FIX = "35ad85f16abccd951a780f343bf372ed46004f63"  # cc004/PCRCalculator#41
ATTACK = "Assets/Scrips/Elements/UnitActionController.cs"
BATTLE = "Assets/Scrips/Elements/Battle/"
PROJECT = "PCRCalculatorServer/PCRCalculatorServer.csproj"
FILES = (
    BATTLE + "BattleManager.cs", BATTLE + "BattleSimulationServer.cs",
    BATTLE + "BattleStatistics.cs", BATTLE + "MyGameCtrl.cs",
    "Assets/Scrips/Elements/UnitCtrl.cs", "PCRCalculatorServer/ApiController.cs",
    "PCRCalculatorServer/ThreadController.cs",
)
INPUTS = (
    "Assets/Scrips", "Assets/Spine/spine-csharp",
    "Assets/Spine/spine-unity/Asset Types", "Assets/StreamingAssets",
    "Assets/Plugins/x64/sqlite3.dll", "PCRCalculatorServer", "LICENSE",
)
EXPECTED = "NO_CRIT_EVENT%3BNO_PROB_EVENT%3BREDUCE_ANALYSE%3BENABLE_THREADING"
# profile -> (Timing source, optional second patch). Old builds used the project's
# original constants. The later builds retained expected damage without DONT_USE_EX.
LEGACY = {"events", "buttons", "pilot", "observe", "planner", "diagnostic"}
PROFILES = {
    "replay": ("replay", None),
    "events": ("events", "events"),
    "buttons": ("replay", None),
    "pilot": ("pilot", None),
    "observe": ("replay", "observe"),
    "planner": ("planner", None),
    "diagnostic": ("diagnostic", "diagnostic"),
    "guide": ("guide", None),
    "beam": ("beam", "beam"),
    "beam-seals": ("beam-seals", "beam"),
    "beam-boss": ("beam-boss", "beam"),
}
for suffix in ("05", "06", "08", "08tp", "18", "19", "20", "21", "21eyes", "23", "28"):
    PROFILES["meter" + suffix] = ("replay", "meter" + suffix)


def git(*args):
    subprocess.run(["git", "-c", "core.autocrlf=false", *args], cwd=ROOT, check=True)


def archive(path, inputs):
    git("archive", "--format=zip", "-0", "--output", str(path), BASE, "--", *inputs)


def apply(tree, name):
    git("apply", "--whitespace=nowarn", "--directory=" + tree.relative_to(ROOT).as_posix(),
        str(HERE / "patches" / (name + ".patch")))


def install_rate_fix(tree):
    """Use exactly the upstream controller, preserving the pinned research base."""
    path = tree / ATTACK
    old = path.read_bytes()
    new = subprocess.check_output(["git", "show", RATE_FIX + ":" + ATTACK], cwd=ROOT)
    before = b"_additionalAttackEnhance / 10000.0f + 1.0f"
    after = b"_additionalAttackEnhance / 10000.0 + 1.0"
    if old.count(before) != 1 or old.replace(before, after) != new:
        raise SystemExit("Unexpected UnitActionController change in upstream #41")
    path.write_bytes(new)


def prepare(tree, source, profile, archived=False):
    timing, extra = PROFILES[profile]
    with zipfile.ZipFile(source) as package:
        package.extractall(tree)
    if not archived:
        install_rate_fix(tree)
    # Only the edited files need canonical line endings for git apply.
    for name in FILES:
        path = tree / name
        path.write_bytes(path.read_text(encoding="utf-8-sig").encode("utf-8"))
    apply(tree, "hooks")
    if extra:
        apply(tree, extra)
    shutil.copyfile(HERE / "src/SetPlan.cs", tree / BATTLE / "SetPlan.cs")
    shutil.copyfile(HERE / "src" / timing / "Timing.cs", tree / BATTLE / "Timing.cs")


def fingerprint(tree):
    """Check text including whitespace, ignoring UTF-8 BOM, line endings and trailing empty lines."""
    digest = hashlib.sha256()
    for name in sorted((*FILES, BATTLE + "SetPlan.cs", BATTLE + "Timing.cs")):
        digest.update(name.encode() + b"\0")
        text = (tree / name).read_text(encoding="utf-8-sig").rstrip("\n")
        digest.update(text.encode() + b"\0")
    return digest.hexdigest()


def check():
    hashes = json.loads((HERE / "sources.json").read_text(encoding="utf-8"))
    if set(hashes) != set(PROFILES):
        raise SystemExit("Profile list differs from sources.json")
    with tempfile.TemporaryDirectory(dir=OUT) as temp:
        source = Path(temp) / "base.zip"
        archive(source, (*FILES, ATTACK))
        for key in PROFILES:
            tree = Path(temp) / key
            prepare(tree, source, key, archived=True)
            value = fingerprint(tree)
            if value != hashes[key]:
                raise SystemExit(f"{key}: unexpected source fingerprint {value}")
            install_rate_fix(tree)
            print(f"{key:15} OK  {value[:12]}  + upstream #41")


def build(profile, viewers=False, archived=False):
    if profile == "diagnostic":
        print("DIAGNOSTIC ONLY: this profile can change combat rules.", flush=True)
    work = Path(tempfile.mkdtemp(prefix=profile + "-", dir=OUT))
    print("Workspace:", work, flush=True)
    print("Attack multiplier:", "research-20261224" if archived else "upstream #41", flush=True)
    with tempfile.TemporaryDirectory(dir=OUT) as temp:
        source = Path(temp) / "base.zip"
        archive(source, INPUTS)
        prepare(work / "src", source, profile, archived=archived)
    binary = work / ("engine3" if viewers else "bin")
    command = ["dotnet", "build", str(work / "src" / PROJECT), "-c", "Release",
               "-o", str(binary), "--nologo"]
    if profile not in LEGACY:
        command.append("-p:DefineConstants=" + EXPECTED)
    subprocess.run(command, cwd=work, check=True)
    if viewers:
        for project in sorted((HERE / "viewers").rglob("*.csproj")):
            dest = work / project.relative_to(HERE / "viewers")
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(project, dest)
            shutil.copyfile(project.with_name("Program.cs"), dest.with_name("Program.cs"))
            subprocess.run(["dotnet", "build", str(dest), "-c", "Release", "--nologo"],
                           cwd=work, check=True)
    print("Server:", binary)
    print("Sources:", work / "src")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    commands.add_parser("check", help="apply all patch sets without running .NET")
    viewers = commands.add_parser("viewers", help="build the legacy buttons server and pose projects")
    compile_one = commands.add_parser("build", help="build a server, without starting it")
    compile_one.add_argument("profile", nargs="?", default="replay", choices=list(PROFILES))
    for command in (compile_one, viewers):
        command.add_argument("--archived", action="store_true",
                             help="reproduce research-20261224 without upstream #41")
    args = parser.parse_args()
    OUT.mkdir(exist_ok=True)
    if args.action == "check":
        check()
    elif args.action == "viewers":
        build("buttons", viewers=True, archived=args.archived)
    else:
        build(args.profile, archived=args.archived)
