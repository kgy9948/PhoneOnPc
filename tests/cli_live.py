"""명령줄을 실제로 시험 (정한 에뮬레이터만).  python tests/cli_live.py <PhoneOnPc 폴더> <시험 APK> [emulator-5580]
포터블 사본에서 돌려 사용자 설정을 건드리지 않음. PHONEONPC_ONLY 로 다른 기기는 보이지도 않음"""
import json, os, shutil, subprocess, sys, tempfile, time, zipfile
src, apk = map(os.path.abspath, sys.argv[1:3]); S = sys.argv[3] if len(sys.argv) > 3 else "emulator-5580"; assert S.startswith("emulator-")
W = tempfile.mkdtemp(prefix="phoneonpc-cli-"); D = os.path.join(W, "app"); shutil.copytree(src, D, ignore=shutil.ignore_patterns("data")); open(os.path.join(D, "portable.txt"), "w").close(); os.makedirs(D + "/data"); json.dump({"lang": "ko"}, open(D + "/data/settings.json", "w"))
env = dict(os.environ, PHONEONPC_ONLY=S); env.pop("ANDROID_SERIAL", None); ok = bad = 0
def run(*a, js=True, inp=None, t=120):
    p = subprocess.run([D + "/PhoneOnPc.exe", *a, *(["--json"] if js else [])], capture_output=True, env=env, cwd=W, timeout=t, input=inp, creationflags=0x08000000); o = p.stdout.decode("utf-8", "replace")
    if not js: return p.returncode, o, p.stderr.decode("utf-8", "replace")
    try: return json.loads(o)
    except ValueError: return [json.loads(l) for l in o.splitlines() if l.startswith("{")] or {"bad": o + p.stderr.decode("utf-8", "replace")}
def T(c, name, got=""):
    global ok, bad
    if c: ok += 1
    else: bad += 1; print("FAIL", name, str(got)[:400])
d = run("devices"); T(len(d) == 1 and d[0]["serial"] == S and d[0]["battery"] >= 0, "devices", d)
T(run("shell", "echo", "a", "b;", "exit", "3")["code"] == 3, "shell code"); c, o, e = run("shell", "echo 한글 $((1+2))", js=False); T(o.strip() == "한글 3", "shell text", o); c, o, e = run("shell", js=False, inp=b"echo hi-$((2*21))\nexit 5\n"); T("hi-42" in o and c == 5, "interactive shell", (c, o))
i = run("info"); T(i["sdk"] > 25 and i["storageTotal"] > 0 and "x" in i["screen"], "info", i); T(run("props", "ro.build.version.sdk")["ro.build.version.sdk"] == str(i["sdk"]), "props"); T("adb_enabled" in run("props", "global", "adb_enabled"), "settings")
f = os.path.join(W, "시험 폴더"); os.makedirs(f + "/안"); open(f + "/안/글 1.txt", "w", encoding="utf-8").write("안녕\n"); open(f + "/b.bin", "wb").write(os.urandom(3_000_001))
r = run("push", f, "/sdcard/Download"); T(r["ok"] and r["files"] == 2, "push", r); l = run("ls", "/sdcard/Download/시험 폴더"); T({x["name"] for x in l} == {"안", "b.bin"}, "ls", l)
r = run("pull", "/sdcard/Download/시험 폴더", os.path.join(W, "back")); T(r["files"] == 2 and open(W + "/back/시험 폴더/b.bin", "rb").read() == open(f + "/b.bin", "rb").read(), "pull", r); r = run("rm", "/sdcard/Download/시험 폴더", "-y"); T(r["ok"], "rm", r); T("error" in run("ls", "/sdcard/Download/시험 폴더"), "gone")
pk = subprocess.run([os.path.join(os.environ["LOCALAPPDATA"], "Android/Sdk/build-tools/35.0.0/aapt2.exe"), "dump", "packagename", apk], capture_output=True, text=True).stdout.strip()
run("uninstall", pk, "-y"); r = run("install", apk); T(r.get("installed") == 1, "install", r); a = [x for x in run("apps") if x["package"] == pk]; T(len(a) == 1 and a[0]["name"] != pk, "apps", a); T(run("launch", pk).get("ok"), "launch"); time.sleep(3); m = run("monitor", "-n", "1"); T(pk in m["app"], "monitor app", m["app"]); T(m["cpu"] > 0 and m["processes"], "monitor", m)
r = run("extract", pk, W); T(r["ok"] and os.path.getsize(r["file"]) == os.path.getsize(apk), "extract", r); T(run("disable", pk).get("ok") and any(x["package"] == pk for x in run("apps", "--disabled")), "disable"); T(run("enable", pk).get("ok"), "enable"); T(run("clear", pk, "-y").get("ok"), "clear")
z = os.path.join(W, "x.xapk"); zipfile.ZipFile(z, "w").write(apk, "a/base.apk"); r = run("install", z); T(r.get("installed") == 1, "xapk", r); open(W + "/bad.apk", "wb").write(b"PK nope"); r = run("install", W + "/bad.apk"); T(not r["ok"] and "망가" in r["errors"][0], "bad apk", r); T(run("uninstall", pk, "-y").get("ok"), "uninstall")
sp = next((x for x in run("apps", "--all") if x["package"] in ("com.android.chrome", "com.google.android.youtube", "com.google.android.apps.photos")), None); r = run("extract", sp["package"], W); T(r["ok"], "extract big", r); print("  ", os.path.basename(r["file"]), os.path.getsize(r["file"]) >> 20, "MB")
if r["file"].endswith(".apks"): q = run("install", r["file"], t=300); T(q.get("installed") == 1, "split install", q)
p = os.path.join(W, "s.png"); r = run("screenshot", p); T(r["ok"] and open(p, "rb").read(4) == b"\x89PNG", "screenshot"); run("key", "HOME"); time.sleep(1); u = run("ui"); T(len(u) > 5 and any(x["w"] > 0 for x in u), "ui", len(u)); T(run("key", "nope", js=False)[0] == 2, "bad key")
T(run("clip", "클립 시험 ✓").get("ok"), "clip set"); T(run("clip").get("text") == "클립 시험 ✓", "clip get", run("clip"))
x = run("logcat", "-d", "-n", "50"); T(len(x) == 50 and all(k in x[0] for k in ("tag", "level", "text")), "logcat", len(x)); r = run("forward", "0", "9"); r = run("forward", "tcp:0", "tcp:9"); T(r["ok"] and r["local"].startswith("tcp:"), "forward", r); T(any(z["from"] == r["local"] for z in run("forward", "list")), "forward list"); T(run("forward", "remove", r["local"]).get("ok"), "forward remove")
open(W + "/m.txt", "w", encoding="utf-8").write("# 시험\nkey HOME\nrepeat 2\n  sleep 0.1\nend\nopen https://example.com\nsleep 2\nshell input keyevent 3\nscreenshot " + W.replace("\\", "/") + "/m.png\n"); r = run("run", W + "/m.txt"); T(r[0]["ok"] and os.path.exists(W + "/m.png"), "macro", r); open(W + "/n.txt", "w").write("tapp 1 2\n"); T("1" in str(run("run", W + "/n.txt").get("error")), "macro error")
r = run("record", W + "/r.mp4", "--time", "4", "--no-window", "--no-audio"); T(r.get("ok") and os.path.getsize(W + "/r.mp4") > 1000, "record", r)
r = run("backup", W + "/bk", "--no-files"); T(os.path.exists(W + "/bk/backup.json") and r["apps"] > 0, "backup", r); T(run("server")["running"], "server"); T(run("devices", js=False)[1].count("\n") >= 2, "table"); T(run("-s", "nothing", "info").get("ok") is False, "unknown device")
shutil.rmtree(W, True); print("OK" if not bad else "FAILED", ok, "passed", bad, "failed"); sys.exit(bad > 0)
