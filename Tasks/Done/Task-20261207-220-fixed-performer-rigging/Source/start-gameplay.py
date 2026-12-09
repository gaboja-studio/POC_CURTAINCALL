"""Run from the project root with the live Editor open: python <this file> Penguin Seal Cat Monkey Lobby.
Each take starts at the title. Artifacts under Library/StartGameplay retain real frame timestamps."""
import argparse
import shutil
import subprocess
import json
from pathlib import Path
import time

ROOT = Path("Library/StartGameplay")
SOURCE = Path(__file__).with_suffix(".cs").resolve()



def command(unity, name, args=()):
    call = [unity, "command", name, *map(str, args), "--project-path", str(Path.cwd()),
            "--caller", "plugin", "--skill", "unity-pipeline", "--timeout", "200", "--json", "--no-banner"]
    result = subprocess.run(call, capture_output=True, encoding="utf-8", errors="replace", timeout=215)
    data = json.loads(result.stdout)
    if result.returncode or not data["success"]:
        raise RuntimeError(data.get("errors") or result.stderr)
    return data["data"]["result"]


def until_play(unity, playing):
    deadline = time.monotonic() + 90
    while time.monotonic() < deadline:
        try:
            state = command(unity, "editor_status")
            if state["playMode"] == ("playing" if playing else "stopped") and not state["compiling"]:
                return
        except (ValueError, RuntimeError):
            pass  # Pipeline reconnects after a Play Mode domain reload.
        time.sleep(1)
    raise TimeoutError("Play Mode transition")


def capture(unity, subject):
    folder = ROOT / (subject + "-" + time.strftime("%Y%m%d-%H%M%S"))

    def run(entry, args=None):
        options = ["--file", SOURCE, "--entry", "StartGameplay." + entry]
        if args:
            options += ["--args", json.dumps(args,separators=(",",":"))]
        value = command(unity, "run_script", options)
        if not value.get("success"):
            raise RuntimeError(value)
        print(entry, value["result"], flush=True)

    run("Begin")
    try:
        until_play(unity, True)
        run("Run", [subject, folder.as_posix()])
        deadline = time.monotonic() + 230
        while not (folder / "done.txt").exists():
            if (folder / "error.txt").exists():
                raise RuntimeError((folder / "error.txt").read_text(encoding="utf-8-sig"))
            if time.monotonic() > deadline:
                raise TimeoutError(folder)
            time.sleep(1)
    finally:
        command(unity, "editor_stop")
        until_play(unity, False)
        run("Restore")
    return folder


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("subjects", nargs="+", choices=["Penguin","Seal","Cat","Monkey","Lobby"])
    parser.add_argument("--unity", default=shutil.which("unity"), help="Unity CLI executable (default: PATH)")
    args = parser.parse_args()
    if not args.unity:
        parser.error("Pass --unity with the Unity CLI executable or add unity to PATH.")
    for name in args.subjects:
        print(capture(args.unity, name), flush=True)
