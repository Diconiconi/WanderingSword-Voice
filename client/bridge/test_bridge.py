"""Offline UE4SS bridge checks with virtual game objects (Python 3.12).

    python -m pip install lupa
    python -B client/bridge/test_bridge.py

No game, installed mod, voice library or previous release is required.
"""
from pathlib import Path
import configparser
import hashlib
import json

try:
    from lupa.lua54 import LuaRuntime
except ImportError as error:
    raise SystemExit("Install lupa with: python -m pip install lupa") from error

if not __debug__:
    raise RuntimeError("Run without -O")
here=Path(__file__).resolve().parent

pins={"main.lua":"cf38bcdfbd5310aba156f09e16424ffa5f381c6fd0f47e4b45c914defde0ceaf",
      "UE4SS-settings.ini":"b39660b36264fc8716d0ac4b3246ba628277b2fddb92e3b9827b64a310f20ab6"}


def pinned():
    for path,pin in pins.items():
        content=(here/path).read_bytes()
        assert hashlib.sha256(content).hexdigest()==pin,path


pinned()
source=(here/"main.lua").read_text(encoding="utf-8")
for name in ("auto.txt","voice_state.tsv","auto_log","display","registerkey","input",
             "notifygotonextdialog","onoptionclicked","executeingamethread","loopasync",
             "staticfindobject","queueaction","/script/jh.","findfirstof","registertick"):
    assert name not in source.lower(),name
cfg=configparser.ConfigParser(interpolation=None)
cfg.read(here/"UE4SS-settings.ini",encoding="utf-8-sig")
for section,options in {"General":("EnableHotReloadSystem","EnableAutoReloadingLuaMods"),
                        "Debug":("ConsoleEnabled","GuiConsoleEnabled","GuiConsoleVisible"),
                        "Hooks":("HookProcessLocalScriptFunction","HookLocalPlayerExec",
                                 "HookAActorTick","HookGameViewportClientTick","HookProcessConsoleExec")}.items():
    for option in options:
        assert not cfg.getboolean(section,option),option
assert {k for k,v in cfg["Hooks"].items() if k.startswith("hook") and v=="1"}=={
    "hookprocessinternal","hookenginetick","hookuobjectprocessevent","hookustructlink"}
print("PASS release SHA256 pins, disabled GUI / console / hot reload, hook allowlist")

# The tested code only sees this table. No reachable Python, real io, real os,
# dynamic code loading, key registration, polling, focus, VM or game input APIs.
harness=r"""
function(code, scenario)
 local bin="Z:\\纯模拟\\Wandering Sword\\Win64"
 local player=bin.."\\YijianVoice\\Player.exe"
 local event=bin.."\\ue4ss\\Mods\\YijianAudition\\dialogue_events.jsonl"
 local old="previous dialogue records\r\n"
 local file=old
 local keys={"/Script/UMG.TextBlock:SetText","/Script/UMG.RichTextBlock:SetText"}
 local hooks,queue,errors,starts={},{},{},0
 local function unexpected(key)
    errors[#errors+1]=tostring(key)
    error("prohibited call")
 end
 local no={__index=function(_,key)return unexpected(key) end,
           __newindex=function(_,key)return unexpected(key) end}
 local function register(path,fn)
    if (path~=keys[1] and path~=keys[2]) or hooks[path] then unexpected(path) end
    hooks[path]=fn
    return 1,2
 end
 local function opened(path,mode)
    if path==player and mode=="rb" then return {close=function() end} end
    if path~=event then unexpected(path) end
    if mode=="rb" and starts==0 then
        return {seek=function(_,to)assert(to=="end");return #file end,close=function()end}
    elseif mode=="a" then
        return {write=function(_,...)file=file..table.concat({...})end,close=function()end}
    end
    return unexpected(mode)
 end
 local function launched(s)
    if s~='start "" /b "'..player..'" --game '..#file then unexpected(s) end
    starts=starts+1;return true
 end
 local function delayed(ms,fn)
    assert(ms==180);queue[#queue+1]=fn
 end
 local function flush()
    local pending=queue;queue={}
    for _,fn in ipairs(pending) do fn() end
 end
 local function set(kind,id,text,valid)
    local obj=setmetatable({IsValid=function()return valid~=false end,
                            GetFullName=function()return id end},no)
    local wrapped={get=function()return obj end}
    local ftext={get=function()return {ToString=function()return text end}end}
    local r=table.pack(hooks[keys[kind]](wrapped,ftext))
    assert(r.n==0,"hook must not override the return value")
 end
 local function speaker(s)set(1,"BPMV_DialogModuleView_C.TXT_Name",s) end
 local function body(s,k)set(k or 2,"BPMV_DialogModuleView_C.TXT_Cont",s) end
 local function say(w,s,k)speaker(w);body(s,k);flush()end
 local function scroll(s)set(2,"BPMV_FullscreenScroll_C.RTXT_Cont",s)end
 local env=setmetatable({
    io=setmetatable({open=opened},no), os=setmetatable({execute=launched,date=function()return "clock" end},no),
    tostring=tostring,tonumber=tonumber,type=type,pcall=pcall,string=string,
    RegisterHook=register,ExecuteWithDelay=delayed,print=function()end,
    IterateGameDirectories=function()return {Game={Binaries={Win64={__absolute_path=bin}}}}end
 },no)
 assert(load(code,"manual","t",env))()
 assert(starts==1 and hooks[keys[1]] and hooks[keys[2]])
 assert(load(scenario,"events","t",{say=say,body=body,set=set,flush=flush,speaker=speaker,scroll=scroll}))()
 flush()
 assert(#queue==0 and #errors==0 and starts==1,table.concat(errors,","))
 return file:sub(#old+1)
end
"""
vm=LuaRuntime(register_eval=False,register_builtins=False)
run=vm.eval(harness)
def trace(script):
    stream=[json.loads(row) for row in run(source,script).splitlines()]
    assert stream.pop(0)=={"time":"clock","event":"bridge_started","version":4}
    result=[]
    for item in stream:
        if item=={"event":"stop"}:
            result.append(None)
        else:
            assert item["event"]=="dialogue" and set(item)=={"time","event","source","speaker","text"}
            result.append((item["speaker"],item["text"],item["source"]))
    return result


a=("甲","你好","dialogue")
b=("乙","你好","dialogue")
c=("乙","回去","dialogue")
n=("旁白","山洞","narration")
cases=[
    ('say("甲","你好",1);say("乙","<color>回去</>",2)',[a,None,c]),
    ('say("甲","你好",2);say("乙","回去",1)',[a,None,c]),
    ('say("甲","你好",1);say("甲","你好",1);say("甲","你好",2)',[a]),
    ('say("甲","你好",2);say("乙","你好",2)',[a,None,b]),
    ('say("甲","你好",1);body("",2);say("甲","你好",2)',[a,None,a]),
    ('say("甲","你好",2);body("",1);body("",2)',[a,None]),
    ('speaker("甲");body("你",1);body("你好",2)',[a]),
    ('speaker("甲");body("你好",2);body("",1)',[]),
    ('say("甲","你好",1);body("替代");body("",1)',[a,None]),
    ('say("甲","你好",1);speaker("乙");body("新句");body("回去")',[a,None,c]),
    ('say("甲","你好");scroll("山洞");flush();scroll("")',[a,None,n,None]),
    ('scroll("山洞");scroll("山洞");flush();say("甲","你好")',[n,None,a]),
    ('set(1,"BPVE_DialogModule_Narration_C.TXT_Cont","山洞")',[("旁白","山洞","dialogue")]),
    ('set(1,"BPMV_DialogModuleView_C.TXT_Cont","无效",false)',[]),
    ('for i=1,10000 do set(2,"BPMV_Settings_C.TXT_Cont","升级") end',[]),
    ('say("甲","你好");for i=1,1000 do flush() end',[a]),
]
for scenario,result in cases:
    got=trace(scenario)
    assert got==result,(scenario,got,result)
print(f"PASS {len(cases)} fixtures, ordinary/rich switches, duplicate, clear, invalid, stale, 10000 unrelated events")
print("PASS no input, progression, choices, status I/O, recurring timer, return override or extra hook")
for reason,scenario,expected in (
    ("scroll narration", 'scroll("山洞");flush();scroll("山洞")', n),
    ("empty speaker", 'say("","山洞",1);say("","山洞",1)', ("旁白","山洞","dialogue")),
    ("tag-only refresh", 'say("甲","你好",1);say("甲","<red>你好</>",2)', a)):
    assert trace(scenario)==[expected],reason
    print("PASS duplicate refresh emits once",reason)
system="即将进入剧情战斗，建议少侠及时调整战斗模式。"
assert trace(f'say("甲","{system}");say("乙","{system}")')==[("旁白",system,"system")]
assert trace('say("甲","你好");scroll("山洞");flush();scroll("山洞");flush();scroll("");scroll("山洞")')==[a,None,n,None,n]
assert trace('say("甲","你好");body("  <b>你好</> ");flush();body("<br>");say("甲","你好")')==[a,None,a]
assert trace('say("甲","你好");body(" <b>你好</> ");say("乙","你好")')==[a,None,b]
assert trace('say("甲","你好");body(" <b>你好</> ");body("回去");body("你好")')==[a,None,a]
print("PASS system and stale speaker, replay after clear, rich text, changed speaker, manual interruption")
pinned()
print("PASS source bytes unchanged; file, launcher, window and delay APIs mocked")
