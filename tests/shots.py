"""예시 화면 찍기 (사용자에게 보이지 않는 데스크톱에서, 실제 기기는 건드리지 않음).  python tests/shots.py <PhoneOnPc 폴더> <나올 폴더> [페이지,…] [light-ko,dark-en,…] [크기 WxH]"""
import json, os, shutil, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gui import App, u
src, out = (os.path.abspath(x) for x in sys.argv[1:3]); pages = (sys.argv[3] if len(sys.argv) > 3 and sys.argv[3] else "devices,connect,mirror,files,apps,monitor,log,term,shot,tools,values,batch,macro,settings").split(",")
kinds = sys.argv[4].split(",") if len(sys.argv) > 4 and sys.argv[4] else ["light-ko", "dark-ko", "light-en", "dark-en"]
size = tuple(map(int, sys.argv[5].split("x"))) if len(sys.argv) > 5 else None
os.makedirs(out, exist_ok=True)
for kd in kinds:
    th, lg = kd.rsplit("-", 1); d = os.path.join(out, "app-" + kd); shutil.rmtree(d, True); shutil.copytree(src, d, ignore=shutil.ignore_patterns("data", "tools")); os.makedirs(os.path.join(d, "data")); open(os.path.join(d, "portable.txt"), "w").close()
    json.dump({"theme": th, "lang": lg, "boot.anim": False, "firstrun.done": True, "update.auto": False}, open(os.path.join(d, "data", "settings.json"), "w"))
    a = App(os.path.join(d, "PhoneOnPc.exe"), d, "--demo"); e = time.time() + 20
    while not a.tops() and time.time() < e: time.sleep(.2)
    time.sleep(1.2); w = a.tops()[0]
    if size: u.SetWindowPos(w, 0, 0, 0, size[0], size[1], 0x16); time.sleep(.5)
    def req(t): open(os.path.join(d, "data", "open.req"), "w", encoding="utf-8").write(t)
    for p in pages:
        p, *do = p.split("+"); req("page:" + p); time.sleep(1.0)
        for x in do: req("do:" + x); time.sleep(.9)
        name = "-".join([p] + do) + "-" + kd; tops = a.tops(); a.shot(tops[0], os.path.join(out, name + ".png"))
        if p in ("settings", "tools", "connect", "mirror"):
            hosts = sorted((c for c in a.kids(w) if a.rect(c)[3] > 400), key=lambda c: -a.rect(c)[2])[:5]
            for i in range({"tools": 4, "settings": 4}.get(p, 2)):
                for c in hosts: u.PostMessageW(c, 0x115, 3, 0)
                time.sleep(.4); a.shot(w, os.path.join(out, f"{name}-{i+1}.png"))
    req("exit"); a.p.wait(5); a.p.poll() is None and a.p.kill(); shutil.rmtree(d, True)
print("ok")
