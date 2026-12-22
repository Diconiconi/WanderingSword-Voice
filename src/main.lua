-- Wandering Sword Voice Mod - native dialogue event bridge
-- Captures only the game's confirmed dialogue widgets. No OCR and no PAK changes.

-- Adapted for local partial audition. See LICENSE-CODE.txt (MIT).
local TAG = "[YJVOICE]"
local DIALOGUE_WIDGET = "BPMV_DialogModuleView"
local DIALOGUE_NARRATION_WIDGET = "BPVE_DialogModule_Narration"
local FULLSCREEN_SCROLL_WIDGET = "BPMV_FullscreenScroll"
local NAME_WIDGET_SUFFIX = ".TXT_Name"
local CONTENT_WIDGET_SUFFIX = ".TXT_Cont"
local SCROLL_CONTENT_WIDGET_SUFFIX = ".RTXT_Cont"
local STABLE_DELAY_MS = 180

local SYSTEM_NARRATOR_TEXTS = {
    ["即将进入剧情战斗，建议少侠及时调整战斗模式。"] = true,
}

local current_speaker = ""
local current_content = ""
local speaking = false
local content_sequence = 0
local last_emitted_key = ""

local function json_escape(value)
    value = tostring(value or "")
    return value:gsub('[%z\1-\31\\"]', function(char)
        local replacements = {
            ['"'] = '\\"',
            ['\\'] = '\\\\',
            ['\b'] = '\\b',
            ['\f'] = '\\f',
            ['\n'] = '\\n',
            ['\r'] = '\\r',
            ['\t'] = '\\t',
        }
        return replacements[char] or string.format("\\u%04x", string.byte(char))
    end)
end

local function trim(value)
    return (tostring(value or ""):gsub("^%s+", ""):gsub("%s+$", ""))
end

local function clean_rich_text(value)
    value = tostring(value or "")
    value = value:gsub("<[^>]*>", "")
    value = value:gsub("#nl", "\n")
    value = value:gsub("\\n", "\n")
    return trim(value)
end

local function ends_with(value, suffix)
    return suffix == "" or value:sub(-#suffix) == suffix
end

local function unwrap(value)
    if value == nil then return nil end
    local ok, unwrapped = pcall(function() return value:get() end)
    if ok then return unwrapped end
    return value
end

local function value_to_string(value)
    value = unwrap(value)
    if value == nil then return nil end
    if type(value) == "string" then return value end
    local ok, converted = pcall(function() return value:ToString() end)
    if ok and type(converted) == "string" then return converted end
    return nil
end

local function object_full_name(value)
    local object = unwrap(value)
    if object == nil then return nil end
    local valid_ok, is_valid = pcall(function() return object:IsValid() end)
    if not valid_ok or not is_valid then return nil end
    local name_ok, full_name = pcall(function() return object:GetFullName() end)
    if not name_ok then return nil end
    return tostring(full_name)
end

-- Windows builds of Lua can use the ANSI file API even when UE reports UTF-8.
-- The installer substitutes only hex digits, never a shell command or source.
local encoded_bin = "__YJ_ANSI_BIN__"
local function resolve_output_path()
    local ok, directories = pcall(IterateGameDirectories)
    if ok and directories and directories.Game and directories.Game.Binaries
        and directories.Game.Binaries.Win64 then
        local node = directories.Game.Binaries.Win64
        if type(node.__absolute_path) == "string" then
            local base=node.__absolute_path:gsub("[/\\]+$","")
            if encoded_bin:match("^%x+$") then
                local probe=io.open(base.."\\YijianVoice\\Player.exe","rb")
                if probe then probe:close()
                else
                    base=encoded_bin:gsub("%x%x",function(pair) return string.char(tonumber(pair,16)) end)
                end
            end
            return base.."\\ue4ss\\Mods\\YijianAudition\\dialogue_events.jsonl"
        end
    end
    return ".\\ue4ss\\Mods\\YijianAudition\\dialogue_events.jsonl"
end

local output_path = resolve_output_path()
local auto_path = output_path:gsub("dialogue_events%.jsonl$", "auto.txt")
local write_failed=false
local function set_armed(enable)
    local f=io.open(auto_path,"wb")
    if not f then write_failed=true; return false end
    local ok=f:write(enable and "1" or "0")
    local closed=f:close()
    write_failed=not ok or not closed
    return not write_failed
end
local function armed()
    if write_failed then
        set_armed(false)
        return false
    end
    local f=io.open(auto_path,"rb")
    if not f then return false end
    local value=f:read(4)
    f:close()
    return value=="1"
end

-- Only launch the installed, fixed-name sibling. No user text is a command.
local function start_voice()
    local base=output_path:match("^(.*)\\ue4ss\\Mods\\YijianAudition\\dialogue_events%.jsonl$")
    if not base or not base:match("^%a:[/\\]") or base:find('[%%!"<>|\r\n]') then return false end
    local exe=base.."\\YijianVoice\\Player.exe"
    local file=io.open(exe,"rb")
    if not file then return false end
    file:close()
    local stream=io.open(output_path,"rb")
    local offset=0
    if stream then offset=stream:seek("end") or 0;stream:close() end
    if type(os.execute)~="function" then return false end
    local ok=os.execute('start "" /b "'..exe..'" --game '..string.format("%d",offset))
    return ok==true or ok==0
end

local function append_line(line)
    local file, error_message = io.open(output_path, "a")
    if not file then
        print(string.format("%s cannot open event file: %s (%s)\n", TAG,
            output_path, tostring(error_message)))
        return false
    end
    file:write(line, "\n")
    file:close()
    return true
end

-- Inserted into the original bridge at build time; no dynamic source loading.
local Auto = {}
do
    local session = string.format("%x-%x-%x", os.time(), math.random(1,2147483646), math.floor(os.clock()*1000))
    local reply = output_path:gsub("dialogue_events%.jsonl$", "voice_state.tsv")
    local mode, pending, awaiting, lastChange = "off", nil, nil, 0
    local own_call, hooks_ok, queued = false, false, false
    local generation = 0

    local function trace(msg)
        print("[YJ-AUTO] "..msg.."\n")
        append_line('{"event":"auto_log","text":"'..json_escape(msg)..'"}')
    end
    local function pause(reason)
        local prev = mode
        mode,pending,awaiting = "off",nil,nil
        generation = generation + 1
        if prev=="live" then set_armed(false) end
        if prev ~= "off" then trace("暂停 · "..reason) end
    end
    local function valid(x) return x ~= nil and x:IsValid() end
    local function same(a,b)
        return valid(a) and valid(b) and a:GetAddress()==b:GetAddress()
    end
    local function ensure(ok, why)
        if not ok then error(why,0) end
    end
    local function inspect(p)
        -- All reads and the single native call are made on the game thread.
        local ui = FindFirstOf("JHNeoUISubsystem")
        ensure(valid(ui), "找不到 JHNeoUISubsystem")
        ensure(ui:IsWindowActive()==true, "游戏窗口未激活")
        local view=ui:GetDialogView()
        ensure(valid(view) and view:IsVisible()==true and view:GetIsEnabled()==true, "对话界面未显示或不可用")
        ensure(view:GetAutoPlay()==false, "原生自动播放已开或无法确认")
        local vm=ui:GetDialogModule()
        ensure(valid(vm) and view:isOwnerVMValid()==true and same(vm,view:GetOwnerVM_Unsafe()), "对话所属模块不一致")
        ensure(vm:GetOptionIsVisual()==false, "有选项或选项状态未知")
        local focus=ui:QueryNeoUIFocusModule()
        ensure(same(vm,focus), "焦点不在对白 · "..(valid(focus) and focus:GetFullName() or "无"))
        ensure(ui:ShouldDisableInputForUI()==false, "界面输入锁定")
        local fight=StaticFindObject("/Script/JH.Default__FightFuncLib")
        ensure(valid(fight) and fight:IsInFight()==false, "战斗或战斗状态未知")
        local gameplay=StaticFindObject("/Script/Engine.Default__GameplayStatics")
        ensure(valid(gameplay) and gameplay:IsGamePaused(view)==false, "游戏暂停或状态未知")
        local main=view.VE_Main
        ensure(valid(main) and main:IsVisible()==true and main:GetIsEnabled()==true, "非普通对话")
        local body=main.TXT_Cont
        ensure(valid(body) and body:IsVisible()==true, "正文不可见")
        if p then
            ensure(p.seq==content_sequence and p.gen==generation, "显示序号变化")
            ensure(body:GetFullName()==p.widget, "正文控件已更换")
            ensure(clean_rich_text(body:GetText():ToString())==p.text, "正文变化或未显示完整")
            local name=main.TXT_Name
            ensure(valid(name) and trim(name:GetText():ToString())==p.who, "人物名变化")
            local id=tostring(view:GetAddress()).."/"..tostring(vm:GetAddress())
            ensure(p.binding==nil or id==p.binding,"对话实例变化")
            p.binding=id
        end
        return vm
    end

    function Auto.invalidate()
        -- A manual step cancels this display immediately. A new one needs a fresh PLAY.
        pending=nil
        lastChange=os.clock()
    end
    function Auto.begin(seq,who,text,source,widget,gen)
        if gen~=generation then return "" end
        if hooks_ok and mode=="off" and armed() then
            mode="live"
            lastChange=os.clock()
            trace("面板连播已开")
        end
        if mode=="off" then return "" end
        if source~="dialogue" or who=="旁白" or who=="" or
            widget:find(DIALOGUE_NARRATION_WIDGET,1,true) or not widget:find(DIALOGUE_WIDGET,1,true) then
            pause("非普通对白")
            return ""
        end
        local token=session.."-"..tostring(seq).."-"..tostring(gen)
        pending={token=token, seq=seq, who=who, text=text, widget=widget,
                 created=os.clock(), gen=gen, lastPulse=os.clock(), lastSerial=0, samples=0,
                 expected=awaiting and awaiting.owner or nil}
        awaiting=nil
        return token
    end
    function Auto.epoch()
        if mode=="off" and not armed() then return -1 end
        return generation
    end
    local function toggle(request)
        if request==mode then pause("手动关闭");return end
        if not hooks_ok then trace("保护回调未就绪，保持手动");return end
        pause("切换模式")
        local ok,reason=pcall(inspect,nil)
        if not ok then trace("未开启 · "..tostring(reason));return end
        if not set_armed(request=="live") then trace("设置不可写，保持手动");return end
        mode=request
        lastChange=os.clock()
        trace((request=="probe" and "仅检测，不推进" or "语音连播已开").." · 从下一条新对白开始")
    end
    local function poll()
        if mode=="off" then return end
        if mode=="live" and not armed() then pause("面板关闭");return end
        if mode=="probe" and armed() then pause("已切换面板模式");return end
        local p=pending
        local now=os.clock()
        if not p then
            if awaiting and now-awaiting.at>2.5 then pause("未收到新字幕，不重试");return end
            if now-lastChange>30 then pause("等待新句超时");return end
            if now-lastChange>0.35 then inspect(nil) end
            return
        end
        ensure(now-p.lastPulse<1.1 and now-p.created<120, "播放器回执超时")
        local vm=inspect(p)
        local f=io.open(reply,"rb")
        if not f then return end
        local state=f:read(256) or ""
        f:close()
        local id,nonce,serial,stamp,action,owner,nextOwner =
           state:match("^([%x%-]+)\t(%x+)\t(%d+)\t(%d+)\t(%u+)\t([%w%-]+)\t([%w%-]+)$")
        if id~=p.token then return end
        ensure(math.abs(os.time()-tonumber(stamp))<=1,"回执已过期")
        ensure(not p.nonce or p.nonce==nonce,"播放器切换")
        if action=="BLOCK" then pause("段末、分支、非白名单或缺音 · "..owner);return end
        if action=="CANCEL" then pause("播放中断");return end
        ensure(not p.expected or owner==p.expected, "剧情顺序变化")
        ensure(tonumber(serial)>=p.lastSerial,"回执倒序")
        if action=="PLAY" then
            ensure(not p.owner or (p.owner==owner and p.nextOwner==nextOwner),"回执目标变化")
            p.nonce,p.owner,p.nextOwner=nonce,owner,nextOwner
            if p.lastSerial~=tonumber(serial) then p.lastPulse=now end
            p.lastSerial=tonumber(serial)
            p.samples=p.samples+1
            return
        end
        ensure(action=="DONE" and p.samples>=1 and p.nonce==nonce and
          p.owner==owner and p.nextOwner==nextOwner and tonumber(serial)>p.lastSerial,
          "没有本句的有效开始及完成通知")
        ensure(pending==p and p.gen==generation and content_sequence==p.seq,"旧回执")
        pending=nil
        lastChange=now
        if mode=="probe" then
            trace("检测通过 · "..owner.." → "..nextOwner.." · 未推进")
            return
        end
        ensure(mode=="live","已关")
        -- Consume before calling. Exactly one step, never an option selection or an input event.
        awaiting={owner=nextOwner,at=now}
        own_call=true
        local ok,err=pcall(function() vm:NotifyGotoNextDialog() end)
        own_call=false
        if not ok then pause("单步失败 · "..tostring(err));return end
        trace("请求单步 · "..owner.." → "..nextOwner)
    end
    local function key(modeWanted)
        if mode=="off" and modeWanted=="live" and armed() then
            set_armed(false);generation=generation+1;trace("连播已关闭");return
        end
        -- Disarm synchronously, even if the game thread is busy.
        if mode==modeWanted then pause("手动关闭");return end
        if mode~="off" then pause("切换模式") end
        local g=generation
        ExecuteInGameThread(function()
            if g==generation then toggle(modeWanted) end
        end)
    end
    function Auto.install()
        local function hook(path,cb)
            local a,b=RegisterHook("/Script/JH."..path,cb)
            ensure(type(a)=="number" and type(b)=="number" and a>=0,"无法注册 "..path)
        end
        local function native() set_armed(false);pause("游戏原生自动播放接管") end
        hook("DialogModuleView:EnableAutoPlay",native)
        hook("DialogModuleMainVE:StartAutoPlay",native)
        hook("DialogModuleVM:NotifyGotoNextDialog",function()
            if not own_call then
                Auto.invalidate()
                generation=generation+1
                awaiting=nil
            end
        end)
        hook("DialogModuleVM:OnOptionClicked",function() set_armed(false);pause("手动选择分支") end)
        RegisterKeyBind(Key.F7,{ModifierKey.CONTROL},function() key("probe") end)
        RegisterKeyBind(Key.F8,{ModifierKey.CONTROL},function() key("live") end)
        LoopAsync(45,function()
            if mode~="off" and not queued then
                queued=true
                ExecuteInGameThread(function()
                    queued=false
                    local ok,err=pcall(poll)
                    if not ok then pause(tostring(err)) end
                end)
            end
            return false
        end)
        hooks_ok=true
        print("[YJ-AUTO] ready / manual by default\n")
    end
end

local function append_session_event()
    local line = string.format(
        '{"time":"%s","event":"bridge_started","version":4}',
        os.date("!%Y-%m-%dT%H:%M:%SZ")
    )
    append_line(line)
    print(string.format("%s native dialogue bridge ready: %s\n", TAG, output_path))
end

local function emit_dialogue(sequence, captured_speaker, captured_content, source, widget, epoch)
    if sequence ~= content_sequence then return end

    local speaker = trim(captured_speaker)
    local text = clean_rich_text(captured_content)
    if text == "" then return end
    if speaker == "" then speaker = "旁白" end

    local dedupe_key = speaker .. "\0" .. text
    if dedupe_key == last_emitted_key then return end
    last_emitted_key = dedupe_key
    local display = Auto.begin(sequence,speaker,text,source,widget,epoch)

    local line = string.format(
        '{"time":"%s","event":"dialogue","display":"%s","source":"%s","speaker":"%s","text":"%s"}',
        os.date("!%Y-%m-%dT%H:%M:%SZ"),
        display, json_escape(source or "dialogue"),
        json_escape(speaker),
        json_escape(text)
    )
    speaking = append_line(line)
end

local function observe_set_text(context, in_text)
    local full_name = object_full_name(context)
    if not full_name then return end

    local is_dialogue = full_name:find(DIALOGUE_WIDGET, 1, true)
        or full_name:find(DIALOGUE_NARRATION_WIDGET, 1, true)
    local is_fullscreen_scroll = full_name:find(FULLSCREEN_SCROLL_WIDGET, 1, true)
    if not is_dialogue and not is_fullscreen_scroll then return end

    local text = value_to_string(in_text)
    if text == nil then return end

    if is_dialogue and ends_with(full_name, NAME_WIDGET_SUFFIX) then
        if current_speaker ~= trim(text) then Auto.invalidate() end
        current_speaker = trim(text)
        return
    end

    local is_dialogue_content = is_dialogue
        and ends_with(full_name, CONTENT_WIDGET_SUFFIX)
    local is_scroll_content = is_fullscreen_scroll
        and ends_with(full_name, SCROLL_CONTENT_WIDGET_SUFFIX)
    if is_dialogue_content or is_scroll_content then
        Auto.invalidate()
        -- Interrupt the previous clip on a new subtitle, including missing clips.
        if speaking and (text ~= current_content or current_speaker ~= last_emitted_key:match("^[^%z]*")) then
            append_line('{"event":"stop"}')
            speaking = false
            last_emitted_key = ""
        end
        current_content = text
        local captured_content = text
        local cleaned_content = clean_rich_text(text)
        if cleaned_content == "" then
            content_sequence = content_sequence + 1
            last_emitted_key = ""
            return
        end
        local source = "dialogue"
        local captured_speaker = current_speaker
        if is_scroll_content then
            source = "narration"
            captured_speaker = "旁白"
        elseif SYSTEM_NARRATOR_TEXTS[cleaned_content] then
            source = "system"
            captured_speaker = "旁白"
        end
        content_sequence = content_sequence + 1
        local sequence = content_sequence
        local epoch = Auto.epoch()
        ExecuteWithDelay(STABLE_DELAY_MS, function()
            emit_dialogue(
                sequence,
                captured_speaker,
                captured_content,
                source, full_name, epoch
            )
        end)
    end
end

local function register_text_hook(function_path)
    local ok, pre_id, post_id = pcall(RegisterHook, function_path, observe_set_text)
    if ok then
        print(string.format("%s hook registered: %s (%s, %s)\n", TAG,
            function_path, tostring(pre_id), tostring(post_id)))
    else
        print(string.format("%s hook unavailable: %s (%s)\n", TAG,
            function_path, tostring(pre_id)))
    end
end

append_session_event()
local launched,started=pcall(start_voice)
if not launched or not started then print("[YJVOICE] Open Settings to start the voice player.\n") end
register_text_hook("/Script/UMG.TextBlock:SetText")
register_text_hook("/Script/UMG.RichTextBlock:SetText")

local auto_ok, auto_error = pcall(Auto.install)
if not auto_ok then print("[YJ-AUTO] disabled: "..tostring(auto_error).."\n") end
