-- Offline test doubles for the dialogue bridge. No UE4SS runtime is required.
-- test_lua.py removes the host OS, module loaders and file APIs before loading this chunk.
now=0
os={clock=function() return now end, date=function() return "2026-01-01T00:00:00Z" end}
io={}

-- Fake game widgets, hooks, and event callbacks.
hooks={};keys={};delays={};count=0
Key={F7=7,F8=8};ModifierKey={CONTROL=999}
function RegisterHook(name,fn) hooks[name]=fn;return 8,9 end
function RegisterKeyBind(k,mods,fn) assert(mods[1]==999);keys[k]=fn end
function ExecuteInGameThread(f) f() end
function ExecuteWithDelay(n,f) table.insert(delays,f) end
function flush() for _,f in ipairs(delays) do f() end;delays={} end
function obj(addr,name)
 return {IsValid=function(o) return not o.invalid end,GetAddress=function() return addr end,
 GetFullName=function()return name or 'test' end,IsVisible=function(o) return not o.hidden end,
 GetIsEnabled=function(o)return not o.disabled end,
 GetText=function(o) return {ToString=function() return o.text end} end}
end
function hook(name) hooks["/Script/JH."..name]() end
body=obj(1,"RichTextBlock BPMV_DialogModuleView_C_12.WidgetTree.VE_Main.WidgetTree.TXT_Cont")
speaker=obj(2,"Text BPMV_DialogModuleView_C_12.WidgetTree.VE_Main.WidgetTree.TXT_Name")
main=obj(3);main.TXT_Cont=body;main.TXT_Name=speaker
vm=obj(4);view=obj(5);ui=obj(6);view.VE_Main=main
vm.GetOptionIsVisual=function() return option or false end
vm.NotifyGotoNextDialog=function() hook("DialogModuleVM:NotifyGotoNextDialog");count=count+1 end
choice_attempts=0
vm.OnOptionClicked=function()
    choice_attempts=choice_attempts+1
    error("Unexpected option selection")
end
view.GetAutoPlay=function() return native or false end
view.GetOwnerVM_Unsafe=function() return vm end
view.isOwnerVMValid=function() return true end
ui.GetDialogView=function() return view end
ui.GetDialogModule=function() return vm end
ui.QueryNeoUIFocusModule=function() return menu and obj(50) or vm end
ui.IsWindowActive=function() return not blur end
ui.ShouldDisableInputForUI=function() return locked or false end
fight=obj(7);fight.IsInFight=function() return battle or false end
gp=obj(8);gp.IsGamePaused=function() return paused or false end
function FindFirstOf(c) assert(c=="JHNeoUISubsystem");return ui end
function StaticFindObject(c)
 if c=="/Script/Engine.Default__GameplayStatics" then return gp end
 if c=="/Script/JH.Default__FightFuncLib" then return fight end
 error(c)
end
function show(w,t)
 speaker.text=w;body.text=t
 hooks["/Script/UMG.TextBlock:SetText"](speaker,w)
 hooks["/Script/UMG.RichTextBlock:SetText"](body,t)
 flush()
end
function ack(id,state,n,owner,nextId,who,ts)
 reply=table.concat({id,who or 'abc123',tostring(n),ts or '1800000000',state,owner or 'M99001',nextId or 'M99002'},'\t')
 tick()
end

-- All paths are keys in memory. A player launch records its command and returns success.
calls={}; opens={}; prints={}; loops={}; writes={}; files={}
events=previous
function print(v) table.insert(prints,tostring(v)) end
function IterateGameDirectories()
    if not bin then return {} end
    return {Game={Binaries={Win64={__absolute_path=bin}}}}
end
os.getenv=function(name)
    if name:upper()=="LOCALAPPDATA" then return "Z:\\Fixture\\Local" end
end
os.execute=function(cmd)
    table.insert(calls,{cmd=cmd,offset=#events})
    return true,"exit",0
end
os.time=function() return 1800000000+math.floor(now) end
local function kind(path)
    local p=path:lower():gsub("/", "\\")
    if p:match("dialogue_events%.jsonl$") then return "events" end
    if p:match("voice_state%.tsv$") then return "reply" end
    if p:match("auto%.txt$") then return "preference" end
    if p:match("\\player%.exe$") then return "player" end
end
local function get(path)
    local k=kind(path)
    if k then return _G[k] end
    return files[path]
end
local function put(path,s)
    local k=kind(path)
    if k then _G[k]=s else files[path]=s end
end
os.rename=function(a,b) put(b,get(a));put(a,nil);return true end
os.remove=function(a) put(a,nil);return true end
io.open=function(path,mode)
    mode=mode or "r"
    table.insert(opens,{path=path,mode=mode})
    local data=get(path)
    local isWrite=mode:match("^[aw]")~=nil
    if kind(path)=="reply" and conflict then return nil,"shared",32 end
    if kind(path)=="preference" and pref_busy then return nil,"shared",32 end
    if not isWrite and not data then return nil,"missing",2 end
    if mode:match("^w") then data="" end
    data=data or ""
    local pos=mode:match("^a") and #data or 0
    local f={}
    function f:read(fmt)
        if fmt=="*a" or fmt=="a" then return data:sub(pos+1) end
        if pos>=#data then return nil end
        if type(fmt)=="number" then
            local bytes=data:sub(pos+1,pos+fmt)
            pos=pos+#bytes
            return bytes
        end
        return data:match("^[^\r\n]*")
    end
    function f:seek(whence,off)
        pos=({set=0,cur=pos,["end"]=#data})[whence or "cur"]+(off or 0)
        return pos
    end
    function f:write(...)
        assert(isWrite)
        local s=table.concat({...})
        if not mode:find("b") then s=s:gsub("\n","\r\n") end
        data=data:sub(1,pos)..s..data:sub(pos+#s+1)
        pos=pos+#s
        put(path,data)
        table.insert(writes,{path=path,bytes=#s})
        return self
    end
    function f:flush() return true end
    function f:close() return true end
    return f
end
-- Deterministic clock and periodic game-thread callbacks.
function LoopAsync(ms,callback)
    table.insert(loops,{period=ms/1000,next=now+ms/1000,fn=callback})
end
function tick()
    local target=now+0.045
    while true do
        local first=nil
        for _,v in ipairs(loops) do
            if not v.done and v.next<=target+0.00000001 and (not first or v.next<first.next) then first=v end
        end
        if not first then break end
        now=first.next
        first.next=first.next+first.period
        first.done=first.fn()
    end
    now=target
end
