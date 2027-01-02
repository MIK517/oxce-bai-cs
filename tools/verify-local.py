"""Run the local verify: the checks and test suites a branch must pass, with the private corpus when it is present.

Usage:
    python tools/verify-local.py                  # everything, the private corpus and the reference battle oracle included
    python tools/verify-local.py --routine        # without Category=PrivateCorpus and Category=BattleOracle (minutes)
    python tools/verify-local.py --quick          # format, code map and inventories only (no build, no tests)
    python tools/verify-local.py --staging        # five-second ticks without an event also run on an adopted shadow (OXCE_VERIFY_STAGING=1, ADR 0058)
    python tools/verify-local.py --fail-on-skip   # a skipped test fails the run (proves the private corpus was present)

The options combine (`--routine --staging`). The solution is built once in Release; the test executables then run
from their Release output with the server GC (the workstation GC starves the parallel tests; the unit tests, which it
does not slow, keep it, as the game runs with it), as up to three
processes started together: the unit tests, the compatibility tests without the private corpus classes, and the
private corpus classes (each one battle or a few, all started at once: their longest battles are the critical
path). Every reuse of a shared test ruleset checks that no test changed it (OXCE_VERIFY_SHARED_CONTENT=1). Format and the
inventory checks run beside them, and the code map (not committed) is written anew. The run stops at the first failed check or
test and prints it.

Output goes to artifacts/verify/: verify.log (every command's full output), one xUnit XML report per suite and a
summary `<UTC time>-<commit>.json` (mode, commit, changed files, each step's result, duration and test counts) that
records the run. stdout gets one line per step and a final line starting "VERIFY PASS" or "VERIFY FAIL"; the exit
code is 0 only on a pass. Only one run at a time (a second build hits locked DLLs): artifacts/verify/verify.lock; a
lock older than 120 minutes is taken as left by a stopped run.
"""

import argparse
import datetime
import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
OUT = REPO / "artifacts" / "verify"
LOG = OUT / "verify.log"
LOCK = OUT / "verify.lock"
LOCK_STALE_SECONDS = 120 * 60

BUILD = ["dotnet", "build", "Oxce.slnx", "-c", "Release", "-v", "q", "-nologo"]
FORMAT = ["dotnet", "format", "Oxce.slnx", "--verify-no-changes"]
CHECKS = [
    ("code-map", [sys.executable, "tools/generate-code-map.py"]),
    ("refusal-inventory", [sys.executable, "tools/generate-refusal-inventory.py", "--check"]),
    ("screen-inventory", [sys.executable, "tools/generate-screen-inventory.py", "--check"]),
]
PRIVATE = ("Category", "PrivateCorpus")
ORACLE = ("Category", "BattleOracle")


def trait(kind, pair):
    return [kind, f"{pair[0]}={pair[1]}"]


def executable(project):
    suffix = ".exe" if sys.platform == "win32" else ""
    return str(REPO / "tests" / project / "bin" / "Release" / "net10.0" / (project + suffix))


def suites(routine):
    """(name, command) of each test process."""
    def command(project, report, *filters):
        return [executable(project), "--no-progress", "--report-xunit", "--report-xunit-filename", report + ".xml",
                "--results-directory", str(OUT), *filters]
    found = [("unit-tests", command("Oxce.UnitTests", "unit"))]
    if routine:
        found.append(("compat-tests", command("Oxce.CompatibilityTests", "compat", *trait("--filter-not-trait", PRIVATE),
                                              *trait("--filter-not-trait", ORACLE))))
    else:
        found.append(("compat-tests", command("Oxce.CompatibilityTests", "compat", *trait("--filter-not-trait", PRIVATE))))
        found.append(("compat-private-tests", command("Oxce.CompatibilityTests", "compat-private", "--max-threads", "unlimited",
                                                      *trait("--filter-trait", PRIVATE))))
    return found


def test_counts(output):
    """The 'total / failed / succeeded / skipped' block of a test run summary, as integers."""
    tail = output[output.rfind("Test run summary"):]
    return {key: int(value) for key, value in re.findall(r"^\s*(total|failed|succeeded|skipped):\s*(\d+)", tail, re.M)}


def first_failure(output):
    """The first failed test's block ('failed <name> (<time>)' and its message), or None."""
    match = re.search(r"^failed .*$", output, re.M)
    if match is None:
        return None
    block = output[match.start():].splitlines()
    lines = [block[0]]
    for line in block[1:60]:
        if re.match(r"^(failed|passed|skipped) ", line) or line.startswith("Test run summary"):
            break
        lines.append(line)
    return "\n".join(lines).rstrip()


def stop_tree(process):
    """Stop a process with its children (a test executable may start child processes)."""
    if process.poll() is not None:
        return
    if sys.platform == "win32":
        subprocess.run(["taskkill", "/T", "/F", "/PID", str(process.pid)], capture_output=True)
    else:
        process.kill()
    process.wait()


class Suite:
    def __init__(self, name, command, environment):
        self.name, self.command = name, command
        self.out_path = OUT / f"{name}.out"
        self.out = self.out_path.open("w", encoding="utf-8")
        self.started = time.time()
        # To a file, not a pipe: nobody reads a pipe while the other checks run, and a full one would stall the tests.
        self.process = subprocess.Popen(command, cwd=REPO, stdout=self.out, stderr=subprocess.STDOUT, env=environment)
        self.reported = False

    def output(self):
        return self.out_path.read_text(encoding="utf-8", errors="replace")

    def close(self):
        stop_tree(self.process)
        self.out.close()


class Run:
    def __init__(self, options, log):
        self.options, self.log = options, log
        self.steps, self.failed, self.running = [], [], []

    def report(self, name, command, code, output, started, counts=None, failure=None):
        seconds = int(time.time() - started)
        self.log.write(f"\n===== {name}: {' '.join(command)} (exit {code}) =====\n{output}\n")
        self.log.flush()
        if code == 0 and counts and self.options.fail_on_skip and counts.get("skipped", 0) > 0:
            code, failure = 1, f"{counts['skipped']} tests skipped (--fail-on-skip)"
        detail = ", ".join(f"{key} {counts[key]}" for key in ("total", "failed", "succeeded", "skipped") if key in counts) if counts else ""
        print(f"{name}: {'ok' if code == 0 else 'FAILED'} {detail} ({seconds}s)".replace("  ", " "), flush=True)
        self.steps.append({"step": name, "passed": code == 0, "seconds": seconds, **({"tests": counts} if counts else {})})
        if code != 0:
            self.failed.append(name)
            shown = (failure or output.strip()).splitlines()
            if len(shown) > 20:
                shown = shown[:20] + [f"... ({len(shown) - 20} more lines in {LOG.relative_to(REPO)})"]
            print("\n".join("    " + line for line in shown), flush=True)

    def execute(self, name, command):
        started = time.time()
        done = subprocess.run(command, cwd=REPO, capture_output=True, text=True, encoding="utf-8", errors="replace")
        self.report(name, command, done.returncode, done.stdout + done.stderr, started)

    def stop_tests(self):
        for suite in self.running:
            if suite.process.poll() is None:
                suite.close()
                self.log.write(f"\n===== {suite.name}: stopped after {int(time.time() - suite.started)}s =====\n{suite.output()}\n")
                print(f"{suite.name}: stopped", flush=True)

    def poll_tests(self):
        """Reports each suite that has finished; on a failed test stops the others. False on a failure."""
        for suite in self.running:
            if suite.reported:
                continue
            exited = suite.process.poll() is not None
            output = suite.output()
            failure = first_failure(output)
            if failure is None and not exited:
                continue
            if not exited:
                stop_tree(suite.process)
                output = suite.output()
            suite.reported = True
            code = suite.process.returncode if failure is None else (suite.process.returncode or 1)
            self.report(suite.name, suite.command, code, output, suite.started, test_counts(output), failure)
            if self.failed:
                self.stop_tests()
                return False
        return True

    def main(self):
        steps = list(CHECKS)
        if self.options.quick:
            steps.insert(0, ("format", FORMAT))
        else:
            # The build restores and compiles everything once; the tests then start in the background and the other
            # checks run beside them (format without a restore, so nothing writes obj/ meanwhile).
            self.execute("build", BUILD)
            if self.failed:
                return
            environment = dict(os.environ, OXCE_VERIFY_SHARED_CONTENT="1")
            environment.pop("OXCE_ORACLE", None)
            if self.options.staging:
                environment["OXCE_VERIFY_STAGING"] = "1"
            for name, command in suites(self.options.routine):
                gc = "0" if name == "unit-tests" else "1"
                self.running.append(Suite(name, command, dict(environment, DOTNET_gcServer=gc)))
            steps.insert(0, ("format", FORMAT + ["--no-restore"]))
        for name, command in steps:
            self.execute(name, command)
            if self.failed:
                self.stop_tests()
                return
            if not self.poll_tests():
                return
        while not all(suite.reported for suite in self.running):
            time.sleep(2)
            if not self.poll_tests():
                return


def git(*arguments):
    return subprocess.run(["git", *arguments], cwd=REPO, capture_output=True, text=True).stdout


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--routine", action="store_true", help="leave out the private corpus classes and the battle oracle")
    parser.add_argument("--quick", action="store_true", help="format, code map and inventories only")
    parser.add_argument("--staging", action="store_true", help="run the five-second ticks without an event on an adopted shadow too, a part of them on the private saves (OXCE_VERIFY_STAGING=1)")
    parser.add_argument("--fail-on-skip", action="store_true", help="a skipped test fails the run")
    options = parser.parse_args()
    OUT.mkdir(parents=True, exist_ok=True)
    if LOCK.exists() and time.time() - LOCK.stat().st_mtime < LOCK_STALE_SECONDS:
        print(f"VERIFY FAIL: another verify run is in progress ({LOCK.relative_to(REPO)})")
        return 1
    LOCK.write_text(str(time.time()))
    begun = time.time()
    mode = "quick" if options.quick else "routine" if options.routine else "full"
    mode += " staging" if options.staging and not options.quick else ""
    mode += " fail-on-skip" if options.fail_on_skip else ""
    commit = git("rev-parse", "--short", "HEAD").strip()
    changed = len(git("status", "--short").splitlines())
    run = None
    try:
        with LOG.open("w", encoding="utf-8", newline="\n") as log:
            log.write(f"HEAD {commit}, {changed} changed files, mode {mode}\n")
            run = Run(options, log)
            run.main()
    finally:
        if run is not None:
            for suite in run.running:
                suite.close()
        LOCK.unlink(missing_ok=True)
    seconds = int(time.time() - begun)
    stamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H%M%SZ")
    summary = {"time": stamp, "commit": commit, "changedFiles": changed, "mode": mode, "passed": not run.failed,
               "seconds": seconds, "steps": run.steps}
    summary_path = OUT / f"{stamp}-{commit}.json"
    summary_path.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    verdict = "VERIFY FAIL" if run.failed else "VERIFY PASS"
    failed = f": {', '.join(run.failed)}" if run.failed else ""
    print(f"{verdict} ({mode}){failed} in {seconds}s; summary {summary_path.relative_to(REPO)}")
    return 1 if run.failed else 0


if __name__ == "__main__":
    sys.exit(main())
