"""보이지 않는 데스크톱에서 실제 에뮬레이터로 창을 조작해 봄.  python tests/gui_live.py <PhoneOnPc 폴더> <나올 폴더> [emulator-5580]"""
import json, os, shutil, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
src, out = map(os.path.abspath, sys.argv[1:3]); S = sys.argv[3] if len(sys.argv) > 3 else "emulator-5580"; assert S.startswith("emulator-"); os.environ["PHONEONPC_ONLY"] = S
from gui import App, u
D = os.path.join(out, "app"); shutil.rmtree(D, True); os.makedirs(out, exist_ok=True); shutil.copytree(src, D, ignore=shutil.ignore_patterns("data")); open(D + "/portable.txt", "w").close(); os.makedirs(D + "/data")
json.dump({"theme": "light", "lang": "ko", "boot.anim": False, "firstrun.done": True, "update.auto": False, "mirror.last": {"Audio": False}, "shot.clip": False, "shot.dir": out, "record.dir": out, "mirror.where": sys.argv[4] if len(sys.argv) > 4 else "window"}, open(D + "/data/settings.json", "w"))
a = App(D + "/PhoneOnPc.exe", D, ""); e = time.time() + 20
while not a.tops() and time.time() < e: time.sleep(.2)
time.sleep(4); w = a.tops()[0]
def req(t): open(D + "/data/open.req", "w", encoding="utf-8").write(t)
def snap(n, h=None): a.shot(h or w, os.path.join(out, n + ".png"))
snap("devices"); steps = (sys.argv[5] if len(sys.argv) > 5 else "mirror,files,apps,monitor,log,term,shot,tools,values").split(",")
if "mirror" in steps:
    a.btn("화면 보기"); time.sleep(9)
    for i, h in enumerate(a.tops()): print(i, a.text(h), a.rect(h)); a.shot(h, os.path.join(out, f"mirror-{i}.png"))
    for h in a.tops():
        if h != w: a.close(h)
    time.sleep(3); print("windows after close", len(a.tops()))
waits = {"apps": 14, "monitor": 9, "log": 4, "files": 3, "term": 3, "shot": 5, "tools": 3, "values": 3, "connect": 6}
for p in steps:
    if p == "mirror": continue
    req("page:" + p); time.sleep(waits.get(p, 3)); snap(p)
print(open(D + "/data/log.txt", encoding="utf-8").read()[-1500:] if os.path.exists(D + "/data/log.txt") else "no log")
if "keep" not in sys.argv: a.close(w); a.p.wait(6); print("exit", a.p.poll()); a.p.poll() is None and a.p.kill(); shutil.rmtree(D, True)
