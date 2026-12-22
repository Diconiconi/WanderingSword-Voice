"""Offline bridge regression suite. Run python -B tests/test_lua.py with lupa installed."""
import argparse
import hashlib
import json
from pathlib import Path
import re

from lupa.lua54 import LuaRuntime

TESTS = Path(__file__).resolve().parent
SOURCE = TESTS.parent / "src" / "main.lua"
MOCK = TESTS.joinpath("mock.lua").read_text(encoding="utf-8")
# Synthetic Windows paths, handled entirely by mock.lua on any host.
BIN = r"Z:\Fixture Library\Demo\Binaries\Win64"
PLAYER = BIN + r"\YijianVoice\Player.exe"
EVENT = BIN + r"\ue4ss\Mods\YijianAudition\dialogue_events.jsonl"
PREVIOUS = '{"event":"dialogue","speaker":"旧人物","text":"旧会话，禁止补播"}\r\n'

# Remove host file, process, import, and Python access before loading either Lua chunk.
DISABLE = r"""
python=nil; debug=nil; require=nil; package=nil; load=nil; loadfile=nil; dofile=nil
coroutine=nil; os=nil; io=nil
"""


class Bridge:
    def __init__(self, enabled="1", directory=BIN, player=True, previous=PREVIOUS):
        self.vm = LuaRuntime(register_eval=False, register_builtins=False)
        self.vm.execute(DISABLE)
        self.g = self.vm.globals()
        self.g.bin, self.g.previous = directory, previous
        self.g.preference = enabled
        self.g.player = "MZ" if player else None
        self.vm.execute(MOCK)
        self.vm.execute(SOURCE.read_text(encoding="utf-8-sig"))
        self.g.flush()
        self.advance(12)
        assert self.g["keys"][8] and self.g["keys"][7], list(self.g.prints.values())

    def rows(self):
        return [json.loads(line) for line in self.g.events[len(self.g.previous):].splitlines() if line]

    def logs(self):
        return [r["text"] for r in self.rows() if r["event"] == "auto_log"]

    def advance(self, ticks=1):
        for _ in range(ticks):
            self.g.tick()

    def press(self, key=8):
        self.g["keys"][key]()
        self.advance()

    def show(self, text="这是第一句模拟对白……", armed=True):
        start = len(self.rows())
        self.g.show("演示角色", text)
        rows = [r for r in self.rows()[start:] if r["event"] == "dialogue"]
        assert len(rows) == 1, self.rows()
        row = rows[0]
        assert row["text"] == text and row["speaker"] == "演示角色", row
        assert bool(row["display"]) == armed, (armed, self.rows())
        return row["display"]

    def ack(self, token, action="PLAY", seq=10, owner="M99001", successor="M99002",
            nonce="aa11", age=0):
        self.g.ack(token, action, seq, owner, successor, nonce, str(self.g.os.time() - age))

    def expect(self, n):
        assert self.g.choice_attempts == 0, "Choice selection is never allowed"
        assert self.g.count == n, (self.g.count, n, self.logs())
        assert len(self.g.calls) == 1, list(self.g.prints.values())


def test_startup():
    for old in (PREVIOUS, ""):
        b = Bridge("0", previous=old)
        b.show(armed=False)
        b.advance(72)
        b.expect(0)
        call = b.g.calls[1]
        command = call.cmd.replace("/", "\\")
        assert '"' + PLAYER + '"' in command, command
        match = re.search(r"--game\s+(\d+)\b", command)
        assert match and int(match[1]) == call.offset, (command, call.offset)
        prefix, tail = (b.g.events.encode("utf-8")[:call.offset].decode("utf-8"),
                        b.g.events.encode("utf-8")[call.offset:].decode("utf-8"))
        assert prefix.startswith(old) and all(json.loads(s)["event"] == "bridge_started"
                                              for s in prefix[len(old):].splitlines())
        assert any(json.loads(s)["event"] == "dialogue" for s in tail.splitlines())
        assert len([r for r in b.rows() if r["event"] == "bridge_started"]) == 1
        assert all(row.path == EVENT for row in b.g.writes.values()
                   if row.path.endswith("dialogue_events.jsonl"))
    for directory in (None, r".\Win64", r"Z:\Fixture\%UNSAFE%\Win64"):
        b = Bridge("1", directory=directory)
        assert not len(b.g.calls), "An unverified executable path must never be launched"
    b = Bridge("1", player=False)
    assert not len(b.g.calls), "Missing player"
    for value in ("0", None, "bogus"):
        b = Bridge(value)
        b.show(armed=False)
        b.expect(0)


def test_switches():
    b = Bridge("1")
    b.press()
    assert b.g.preference == "0"
    b.show("预开启撤销", armed=False)
    b.expect(0)
    b = Bridge("0")
    b.show("已显示的句子", armed=False)
    b.g.preference = "1"
    b.advance(16)
    b.expect(0)
    token = b.show()
    b.ack(token)
    b.g.preference = "0"
    b.advance(16)
    b.ack(token, "DONE", 11)
    b.show("外部关闭", armed=False)
    b.expect(0)
    b.press()
    assert b.g.preference.strip() == "1", b.logs()
    token = b.show("按键开启")
    b.ack(token)
    b.press()
    assert b.g.preference.strip() == "0", b.logs()
    b.ack(token, "DONE", 11)
    b.show("按键关闭", armed=False)
    b.expect(0)
    b.press(7)
    token = b.show("仅检测")
    b.ack(token)
    b.ack(token, "DONE", 11)
    b.expect(0)
    assert any("未推进" in msg for msg in b.logs()), b.logs()


def test_interrupted():
    # A blocked preference file cannot enable playback or revive an old token.
    b = Bridge("0")
    b.g.pref_busy = True
    b.press()
    b.g.pref_busy = False
    b.show("设置不可写", armed=False)
    b.expect(0)
    b = Bridge("1")
    token = b.show()
    b.ack(token)
    b.g.pref_busy = True
    b.advance(3)
    b.g.pref_busy = False
    b.ack(token, "DONE", 11)
    b.show("解除占用", armed=False)
    assert b.g.preference == "0"
    b.expect(0)
    # A new subtitle has appeared, but its delayed callback hasn't run yet.
    b = Bridge("1")
    token = b.show()
    b.ack(token)
    b.vm.execute('body.text="中间句";hooks["/Script/UMG.RichTextBlock:SetText"](body,body.text)')
    b.g.hook("DialogModuleVM:NotifyGotoNextDialog")
    b.g.flush()
    assert b.rows()[-1]["display"] == ""
    b.ack(token, "DONE", 11)
    b.expect(0)
    token2 = b.show("切句后新对白")
    b.ack(token, "DONE", 12)
    b.expect(0)
    b.ack(token2, "PLAY", 13)
    b.ack(token2, "DONE", 14)
    b.expect(1)
    # Disable while a completion check is queued to the mock game thread.
    b = Bridge()
    token = b.show()
    b.ack(token)
    b.vm.execute("direct=ExecuteInGameThread;ExecuteInGameThread=function(fn) scheduled=fn end")
    b.ack(token, "DONE", 11)
    b.press()
    b.vm.execute("ExecuteInGameThread=direct;scheduled()")
    b.ack(token, "DONE", 12)
    b.expect(0)
    assert b.g.preference == "0"


def test_deferred_arm():
    # A pre-armed first display can be stepped manually before the first poll.
    # Arming in the middle of stabilization must not retroactively arm that line.
    for initial in ("0", "1"):
        b = Bridge(initial)
        b.vm.execute('''
            speaker.text="演示角色"
            body.text="上屏后延迟期间"
            hooks["/Script/UMG.TextBlock:SetText"](speaker,speaker.text)
            hooks["/Script/UMG.RichTextBlock:SetText"](body,body.text)
        ''')
        if initial == "0":
            b.g.preference = "1"
        else:
            b.g.hook("DialogModuleVM:NotifyGotoNextDialog")
        b.g.flush()
        assert b.rows()[-1]["event"] == "dialogue" and not b.rows()[-1]["display"], b.rows()
        b.advance(5)
        b.expect(0)
        token = b.show("手动进入的下一条新对白")
        b.ack(token)
        b.expect(0)
        b.ack(token, "DONE", 11)
        b.expect(1)


def test_steps():
    b = Bridge()
    token = b.show()
    b.ack(token)
    for i in range(1, 20):
        b.advance(3)
        b.ack(token, seq=10+i)
        b.expect(0)
    b.g.conflict = True
    b.ack(token, "DONE", 30)
    b.advance(5)
    b.expect(0)
    b.g.conflict = False
    b.advance(5)
    b.expect(1)
    token2 = b.show("第二句模拟对白，请等待本句播放完成。")
    assert token != token2
    b.ack(token, "DONE", 31)
    b.expect(1)
    b.ack(token2, "PLAY", 32, "M99002", "M99003")
    b.ack(token2, "DONE", 33, "M99002", "M99003")
    b.ack(token2, "DONE", 33, "M99002", "M99003")
    b.advance(65)
    b.expect(2)
    assert sum("请求单步" in msg for msg in b.logs()) == 2
    assert any("未收到新字幕" in msg for msg in b.logs())


def test_guards():
    for name in ("option", "menu", "blur", "native", "battle", "locked", "paused"):
        b = Bridge()
        token = b.show()
        b.ack(token)
        b.g[name] = True
        b.advance(3)
        b.g[name] = False
        b.ack(token, "DONE", 11)
        b.advance(12)
        b.ack(token, "DONE", 12)
        b.expect(0)
        assert any("暂停" in msg for msg in b.logs()), (name, b.logs())
        assert b.g.preference == "0"
        b.show("恢复后的新句", armed=False)
    for hook in ("DialogModuleView:EnableAutoPlay", "DialogModuleMainVE:StartAutoPlay",
                 "DialogModuleVM:OnOptionClicked", "DialogModuleVM:NotifyGotoNextDialog"):
        b = Bridge()
        token = b.show()
        b.ack(token)
        b.g.hook(hook)
        b.ack(token, "DONE", 11)
        b.advance(4)
        b.expect(0)
    for owner in ("M99005", "-"):
        b = Bridge()
        token = b.show()
        b.ack(token, "BLOCK", 10, owner, "-")
        b.ack(token, "DONE", 11)
        b.expect(0)
        assert any("段末" in msg or "缺音" in msg for msg in b.logs())
        assert b.g.preference == "0"


def test_receipts():
    for fault in ("old", "orphan", "serial", "equal", "nonce", "owner", "next", "expired",
                  "timeout", "not_fresh", "cancel"):
        b = Bridge()
        token = b.show()
        if fault != "orphan":
            b.ack(token)
        if fault == "timeout":
            b.g.conflict = True
            b.advance(27)
            b.g.conflict = False
        if fault == "not_fresh":
            b.advance(27)
        b.ack(token if fault != "old" else "aab-001", "CANCEL" if fault == "cancel" else "DONE",
              {"serial": 9, "equal": 10}.get(fault, 11),
              "M99006" if fault == "owner" else "M99001",
              "M99007" if fault == "next" else "M99002",
              "ee33" if fault == "nonce" else "aa11", age=3 if fault == "expired" else 0)
        b.advance(3)
        b.expect(0)
        if fault in ("timeout", "not_fresh"):
            assert any("超时" in msg for msg in b.logs())


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=SOURCE, help="Path to the local main.lua under test")
    SOURCE = parser.parse_args().source
    print("main.lua SHA256", hashlib.sha256(SOURCE.read_bytes()).hexdigest())
    test_startup()
    print("PASS one mocked absolute launch, UTF-8 byte offset, no relative launch, default off")
    test_switches()
    print("PASS live auto.txt changes, Ctrl+F8 persistence, Ctrl+F7 detection with no step")
    test_interrupted()
    print("PASS blocked settings, manual step during delayed callback, queued DONE disarmed")
    test_deferred_arm()
    print("PASS panel enabled during stabilization, manual step during very first armed display")
    test_steps()
    print("PASS two verified steps, pending/duplicate/old DONE suppressed, no subtitle timeout")
    test_guards()
    print("PASS choice, menu, window focus, native auto, battle, UI locks, pause, 4 hooks, end/missing")
    test_receipts()
    print("PASS 11 stale/invalid/timeout/interruption cases. No OS launch, game I/O or input.")
