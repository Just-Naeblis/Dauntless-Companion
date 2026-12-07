local HEARTBEAT       = 2.0
local PC_SEARCH_EVERY = 3.0
local LINGER          = 1.5
local MAX_BARS        = 2
local IDLE_DROP       = 30.0
local READ_GRACE      = 2.5
local AUTO_START_OVERLAY = true
local HUNT_STATS = true
local PART_BARS = false
local NO_AFK_KICK = false
local NO_VIGNETTE = false

local HIT_HOOK = "/Script/Archon.ArchonCombatTextComponent:MulticastSendMultitypeCombatText"
local TICK_CLASS   = "BP_PlayerCharacter_C"
local TICK_HOOK    = "/Game/Blueprints/BP_PlayerCharacter.BP_PlayerCharacter_C:ReceiveTick"
local RESTART_HOOK = "/Script/Engine.PlayerController:ClientRestart"
local TICK_EVERY   = 0.25

local function log(m) print("[DauntlessCompanion] " .. tostring(m) .. "\n") end
local logged = {}
local function logOnce(k, m) if not logged[k] then logged[k] = true log(m) end end
local Feed = {pipe = true, rate = 30, path = "\\\\.\\pipe\\DauntlessCompanion", f = nil, retryAt = -100, clearAt = -100}
function Feed.send(line)
    local now = os.clock()
    if not Feed.f then
        if now < Feed.retryAt then return false end
        Feed.retryAt = now + 1
        local f, mode
        for _, m in ipairs({"r+b", "wb"}) do
            f = io.open(Feed.path, m)
            if f then mode = m break end
        end
        if not f then
            logOnce("pipewait", "Overlay pipe isn't open yet, trying again every second")
            return false
        end
        pcall(function() f:setvbuf("full", 65536) end)
        Feed.f = f
        log("Connected to the overlay pipe (" .. mode .. ")")
    end
    local ok = Feed.f:write(line, "\n")
    if ok then ok = Feed.f:flush() end
    if ok then return true end
    pcall(function() Feed.f:close() end)
    Feed.f = nil
    log("Overlay pipe closed, reconnecting")
    return false
end
local MP_TEST = false

local function valid(o)
    if not o then return false end
    local ok, v = pcall(function() return o:IsValid() end)
    return ok and v
end

local function nameOf(o)
    local ok, n = pcall(function() return o:GetFullName() end)
    return ok and n or nil
end

local function pathOf(full) return full and full:match("^%S+%s+(.+)$") end

local Dir, DataDir, OutFile

function Feed.put(kind, line)
    if Feed.pipe then return Feed.send(line) end
    local path = kind == "bars" and OutFile or kind == "host" and Feed.hostFile
    if not path then logOnce("nodir", "Unable to locate mod folder, nothing will be written") return false end
    local f = io.open(kind == "host" and path .. ".tmp" or path, "w")
    if not f then logOnce("openfail" .. path, "Couldn't write to " .. path) return false end
    f:write(line)
    f:close()
    if kind == "host" then
        os.remove(path)
        os.rename(path .. ".tmp", path)
    end
    return true
end

local PC_CLASSES = {"player_controller_bp_C", "ArchonPlayerController", "PlayerController"}

local function isLocal(pc)
    local okP, pl = pcall(function() return pc.Player end)
    if not (okP and valid(pl)) then return false end
    local n = nameOf(pl)
    if not n then return false end
    n = n:lower()
    return (n:find("localplayer", 1, true) or n:find("local_player", 1, true)) and true or false
end

local function findLocalPC()
    for _, cls in ipairs(PC_CLASSES) do
        for _, pc in ipairs(FindAllOf(cls) or {}) do
            if valid(pc) then
                local n = nameOf(pc)
                if not (n and n:find("Default__", 1, true)) and isLocal(pc) then return pc end
            end
        end
    end
    return nil
end

local SETTLE_SECONDS = 5
local settleUntil = os.clock() + SETTLE_SECONDS
local pcCache, lastSearch, diagCount = nil, -100, 0
local everFound, missingSince = false, os.clock()
local function getPC(now)
    if valid(pcCache) then return pcCache end
    if pcCache ~= nil then
        pcCache = nil
        missingSince = now
        settleUntil = now + SETTLE_SECONDS
        log(string.format("Map changing, pausing searches for %d s", SETTLE_SECONDS))
    end
    if now < settleUntil then return nil end

    local every = PC_SEARCH_EVERY
    if not everFound then
        local missing = now - missingSince
        if missing >= 120 then every = 30 elseif missing >= 30 then every = 10 end
    end
    if now - lastSearch < every then return nil end
    lastSearch = now
    pcCache = findLocalPC()
    if pcCache then
        everFound = true
        settleUntil = now + SETTLE_SECONDS
        log(string.format("Found local player (%s). Giving the map %d s to finish loading.", nameOf(pcCache) or "?", SETTLE_SECONDS))
    elseif diagCount < 2 then
        diagCount = diagCount + 1
        log("Local player not found yet; still loading")
    end
    return pcCache
end

local function fileExists(path)
    local f = io.open(path, "r")
    if f then f:close() return true end
    return false
end

local function modFolder()
    local function scriptsParent(p)
        if not p then return nil end
        p = p:gsub("^@", "")
        local dir = p:match("^(.*)[/\\][Ss][Cc][Rr][Ii][Pp][Tt][Ss][/\\][^/\\]*$")
        if dir and dir:match("^%a:[/\\]") then return dir end
        return nil
    end
    local ok, info = pcall(function() return debug.getinfo(1, "S") end)
    if ok and info then
        local d = scriptsParent(info.source)
        if d and fileExists(d .. "\\healthbar-overlay.ps1") then return d end
    end
    for entry in tostring(package.path):gmatch("[^;]+") do
        local dir = entry:match("^(.*)[/\\][Ss][Cc][Rr][Ii][Pp][Tt][Ss][/\\]%?%.lua$")
        if dir and dir:match("^%a:[/\\]") and fileExists(dir .. "\\healthbar-overlay.ps1") then return dir end
    end
    return nil
end

Dir = modFolder()
DataDir = Dir and (Dir .. "\\data")
OutFile = DataDir and (DataDir .. "\\healthbar.json")

local function dataDirReady()
    if not DataDir then return false end
    local probe = DataDir .. "\\.write-test"
    local f = io.open(probe, "w")
    if not f then return false end
    f:close()
    os.remove(probe)
    return true
end

local function setUpDataDir()
    if not DataDir then return end
    if not dataDirReady() and type(os.execute) == "function" and not DataDir:find('"', 1, true) then
        pcall(os.execute, 'mkdir "' .. DataDir .. '" 2>nul')
    end
    if not dataDirReady() then
        log("Couldn't write to the data folder. Check the mod folder isn't read-only")
        return
    end
end
do
    local okD, errD = pcall(setUpDataDir)
    if not okD then log("Data folder setup failed: " .. tostring(errD)) end
end

local DEFAULT_SETTINGS = [==[
[Keybinds]
settings_key = F1
clear_key = F4
preview_mode_key = F2
move_up_key = Ctrl+Alt+Up
move_down_key = Ctrl+Alt+Down
move_left_key = Ctrl+Alt+Left
move_right_key = Ctrl+Alt+Right
reset_position_key = Ctrl+Alt+Home
taller_key = Ctrl+Shift+Up
shorter_key = Ctrl+Shift+Down
wider_key = Ctrl+Shift+Right
narrower_key = Ctrl+Shift+Left
reset_size_key = Ctrl+Shift+Home

[Health Bar]
max_bars = 2
health_numbers = true
health_percent = true
number_format = full
name_align = center
name_offset = 0
quarter_marks = true
health_color = #c42824
name_color = #ffffff
number_color = #ffffff
idle_bar_seconds = 30
dead_bar_seconds = 1.5

[Stagger Bar]
stagger_bar = true
stagger_color = #42eff5
divider = true
divider_color = #06080c
divider_thickness = 1

[Part Health Bars]
part_bars = false
part_layout = position
part_flash = true
part_numbers = false
part_percent = true
part_short_names = false
part_armour_color = #46aaff
part_bar_height = auto
hide_additional_parts = true

[Enrage & Aethercharge]
enrage_glow = true
enrage_glow_color = #dc0000
aether_glow = true
aether_glow_color = #03bbda
glow_style = line
glow_size = auto
glow_strength = 0.9

[Animations]
animation_fps = 60

damage_trail = true
damage_trail_color = #f5c76b
damage_trail_min = 7.5

death_shrink = true
death_shrink_seconds = 0.7

glow_animation = true
glow_animation_out = true
glow_animation_seconds = 0.6

[Layout]
stack_upward = auto
side_by_side = false
gap = 0
slant = 0.45

[Health Bar Settings]
health_bars = true
settings_preview = true

[Overlay Settings]
auto_start_overlay = true
overlay_theme = torgadoro
theme_color = #fd7a44
pill_color = #6c1025
theme_icon = torgadoro
close_on_click_outside = true
data_transport = pipe
update_rate = 30
overlay_log = false

[Hunt Stats Settings]
hunt_stats = true

[Build Search Settings]
build_count = 5
owned_only = false
cell_ranks = 3_6
pinned_build_position = left
pinned_build_opacity = 96

[Tweaks]
axe_determination = false
more_behemoths = false
intro_skip = false
instant_grip = false
menu_skip = false
bounty_reroll = false
no_afk_kick = false
no_vignette = false
]==]

local function writeDefaultSettings()
    local base = DataDir
    if not base then return end
    if fileExists(base .. "\\settings.ini") then return end
    local f = io.open(base .. "\\settings.ini", "w")
    if not f then log("Couldn't find settings.ini and couldn't create a new one, so the defaults are being used") return end
    f:write(DEFAULT_SETTINGS)
    f:close()
    log("settings.ini was missing, fresh one with defaults created")
end
do
    local okW, errW = pcall(writeDefaultSettings)
    if not okW then log("Something went wrong making settings.ini: " .. tostring(errW)) end
end

function Feed.readSettings()
    local f = DataDir and io.open(DataDir .. "\\settings.ini", "r")
    if not f then return nil end
    local s = {}
    for line in f:lines() do
        local t = line:gsub("^%s+", ""):gsub("%s+$", "")
        local first = t:sub(1, 1)
        if t ~= "" and first ~= "#" and first ~= ";" and first ~= "[" then
            local k, v = t:match("^([^=]-)%s*=%s*(.*)$")
            if k and v then
                local cut = v:find(";", 1, true) or v:find("#%s") or v:find("#$")
                if cut then v = v:sub(1, cut - 1) end
                v = v:gsub("%s+$", "")
                if k ~= "" and v ~= "" then s[k:lower()] = v end
            end
        end
    end
    f:close()
    return s
end

function Feed.applyNums(s, warn)
    local function num(key, cur, lo, hi)
        local v = s[key]
        if not v then return cur end
        local n = tonumber(v)
        if not n then
            if warn then log(string.format('settings.ini: "%s = %s" isn\'t a number, so I\'m using %s instead', key, v, tostring(cur))) end
            return cur
        end
        return math.max(lo, math.min(hi, n))
    end
    local mb = s.max_bars
    MAX_BARS  = mb and mb:match("^[1-4]$") and tonumber(mb) or 2
    if mb and warn and not mb:match("^[1-4]$") then log(string.format('settings.ini: "max_bars = %s" should be 1-4. Falling back to default of 2.', mb)) end
    LINGER    = num("dead_bar_seconds", LINGER, 0, 60)
    IDLE_DROP = num("idle_bar_seconds", IDLE_DROP, 3, 3600)
    Feed.rate = math.floor(num("update_rate", Feed.rate, 4, 60))
    TICK_EVERY = Feed.pipe and 1 / Feed.rate or 0.25
end

function Feed.flag(s, key, def, quiet)
    local v = s[key] and s[key]:lower()
    if v == "on" or v == "true" or v == "yes" or v == "1" or (v == "auto" and key == "auto_start_overlay") then return true end
    if v == "off" or v == "false" or v == "no" or v == "0" then return false end
    if v and not quiet then log(string.format("settings.ini: %s has to be true or false, default: %s", key, tostring(def))) end
    return def
end

local function loadSettings()
    local s = Feed.readSettings()
    if not s then log("No settings.ini found, using defaults") return end

    local tr = s["data_transport"] and s["data_transport"]:lower()
    if tr == "file" then Feed.pipe = false
    elseif tr == nil or tr == "pipe" then Feed.pipe = true
    else log('settings.ini: data_transport has to be pipe or file, default: pipe') Feed.pipe = true end
    Feed.applyNums(s, true)

    AUTO_START_OVERLAY = Feed.flag(s, "auto_start_overlay", true)
    HUNT_STATS = Feed.flag(s, "hunt_stats", true)
    NO_AFK_KICK = Feed.flag(s, "no_afk_kick", false)
    NO_VIGNETTE = Feed.flag(s, "no_vignette", false)
    Feed.bountyReroll = Feed.flag(s, "bounty_reroll", false)

    log(string.format("Settings loaded: max_bars %d, dead_bar_seconds %s, idle_bar_seconds %s, auto_start_overlay %s, hunt_stats %s, no_afk_kick %s, no_vignette %s, bounty_reroll %s, data_transport %s, update_rate %d",
        MAX_BARS, tostring(LINGER), tostring(IDLE_DROP), tostring(AUTO_START_OVERLAY), tostring(HUNT_STATS), tostring(NO_AFK_KICK), tostring(NO_VIGNETTE), tostring(Feed.bountyReroll), Feed.pipe and "pipe" or "file", Feed.rate))
end
do
    local okS, errS = pcall(loadSettings)
    if not okS then log("Something went wrong reading settings.ini: " .. tostring(errS) .. " (falling back to the defaults)") end
end

local AFK_TIMEOUT = 1000000000.0
local AFK_EVERY = 180.0
local afkGS, afkAt, afkPC = nil, -1000, nil
local function noAfkKick(gs)
    if not valid(gs) then return end
    local auth = false
    pcall(function() auth = gs:HasAuthority() end)
    if auth then return end
    afkGS = gs
    if gs.AFKTimeout ~= AFK_TIMEOUT then gs.AFKTimeout = AFK_TIMEOUT end
    if gs.AFKTimeoutFriendly ~= AFK_TIMEOUT then gs.AFKTimeoutFriendly = AFK_TIMEOUT end
    logOnce("noafk", "No AFK Kick: AFK timer turned off")
end
local function noAfkTick(pc, now)
    if not NO_AFK_KICK then return end
    if pc ~= afkPC then afkPC = pc afkAt = -1000 end
    if now - afkAt < AFK_EVERY then return end
    afkAt = now
    if pc.bNoAFK ~= true then
        local was = pc.bNoAFK
        pc.bNoAFK = true
        logOnce("noafkpc", "No AFK Kick: bNoAFK set on the player controller (was " .. tostring(was) .. ")")
    end
    if afkGS then noAfkKick(afkGS) end
end

local overlayTried = false
local function startOverlay()
    local want = AUTO_START_OVERLAY
    if overlayTried or not want then return end
    overlayTried = true
    if type(os.execute) ~= "function" then
        log("Can't start the overlay automatically here. Run healthbar-overlay.ps1 yourself.")
        return
    end
    local base = modFolder()
    if not base then
        log("Couldn't find healthbar-overlay.ps1 next to Scripts folder. Launch the file manually.")
        return
    end
    local script = base .. "\\healthbar-overlay.ps1"
    if script:find('"', 1, true) then
        log("Didn't auto-start the overlay because a folder path has unusual characters in it")
        return
    end
    local cmd = 'start "" conhost.exe powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "' .. script .. '" -QuitWhenGameCloses'
    log("Starting the overlay: " .. cmd)
    local ok, err = pcall(os.execute, cmd)
    if not ok then log("Couldn't start the overlay: " .. tostring(err)) end
end

local function playerStateOf(src)
    if not valid(src) then return nil end
    local ok, ps = pcall(function() return src.PlayerState end)
    if ok and valid(ps) then return ps end
    for _, field in ipairs({"Instigator", "Owner"}) do
        local ok2, o = pcall(function() return src[field] end)
        if ok2 and valid(o) then
            local ok3, ps2 = pcall(function() return o.PlayerState end)
            if ok3 and valid(ps2) then return ps2 end
        end
    end
    return nil
end

local function addressOf(o)
    local ok, a = pcall(function() return o:GetAddress() end)
    return ok and a or nil
end

local function localPSAddress()
    if not valid(pcCache) then return nil end
    local ok, ps = pcall(function() return pcCache.PlayerState end)
    if ok and valid(ps) then return addressOf(ps) end
    return nil
end

local hitQueue = {}
local function onHits(entries, comp)
    local mine = localPSAddress()
    if not mine then return end
    local hitMine = false
    entries:ForEach(function(i, elem)
        if hitMine then return true end
        local ps = playerStateOf(elem:get().SourceActor)
        if ps and addressOf(ps) == mine then
            hitMine = true
            return true
        end
    end)
    if hitMine and comp and #hitQueue < 32 then hitQueue[#hitQueue + 1] = comp end
end

local attrSets, attrMissAt = {}, {}

local classIsBehemoth = {}
local function behemothByClass(obj)
    local okC, cls = pcall(function() return obj:GetClass() end)
    if not (okC and valid(cls)) then return nil end
    local cname = nameOf(cls)
    if cname and classIsBehemoth[cname] ~= nil then return classIsBehemoth[cname] end
    local result = false
    local ok = pcall(function()
        local c = cls
        for _ = 1, 40 do
            if not valid(c) then break end
            if c:GetFName():ToString() == "ArchonBehemoth" then result = true break end
            c = c:GetSuperStruct()
        end
    end)
    if not ok then return nil end
    if cname then classIsBehemoth[cname] = result end
    return result
end

local behemothByName = {}
local function behemothByList(obj)
    local n = nameOf(obj)
    if not n then return false end
    if behemothByName[n] ~= nil then return behemothByName[n] end
    logOnce("classcheck", "Couldn't read class info, hits are being checked against the behemoth list instead")
    local found = false
    for _, b in ipairs(FindAllOf("ArchonBehemoth") or {}) do
        if valid(b) and nameOf(b) == n then found = true break end
    end
    behemothByName[n] = found
    return found
end

local function hitBehemoth(comp)
    local okO, outer = pcall(function() return comp:GetOuter() end)
    if not (okO and valid(outer)) then return nil end
    local list = {outer}
    local okW, owner = pcall(function() return outer.Owner end)
    if okW and valid(owner) then list[#list + 1] = owner end
    for _, o in ipairs(list) do
        local r = behemothByClass(o)
        if r == nil then r = behemothByList(o) end
        if r then return o end
    end
    return nil
end

local function readNum(obj, prop)
    local ok, v = pcall(function() return obj[prop] end)
    if ok and type(v) == "number" then return v end
    return nil
end

local function partSetHealth(a, slot)
    if slot and slot.setOf == a and valid(slot.set) then
        local m = readNum(slot.set, "MaxHealth")
        if m and m > 0 then return readNum(slot.set, "CurrentHealth") or readNum(slot.set, "Health"), m end
    end
    local hp, mx, best
    pcall(function()
        local asc = a.AbilitySystemComponent
        if not valid(asc) then return end
        asc.SpawnedAttributes:ForEach(function(i, elem)
            local s = elem:get()
            if valid(s) and (nameOf(s) or ""):match("^ArchonHealthAttributeSet") then
                local c = readNum(s, "CurrentHealth") or readNum(s, "Health")
                local m = readNum(s, "MaxHealth")
                if c and m and m > 0 and (not mx or m > mx) then hp, mx, best = c, m, s end
            end
        end)
    end)
    if slot then slot.set, slot.setOf = best, best and a or nil end
    return hp, mx, best
end

function Feed.under(cls, key)
    local path, out = pathOf(key), {}
    if not path then return out end
    for _, o in ipairs(FindAllOf(cls) or {}) do
        local op = valid(o) and pathOf(nameOf(o))
        if op and op:sub(1, #path + 1) == path .. "." then out[#out + 1] = o end
    end
    return out
end

local function attrFor(key, b)
    local a = attrSets[key]
    if valid(a) then return a end
    attrSets[key] = nil
    if b then
        local _, _, d = partSetHealth(b)
        if d then attrSets[key] = d attrMissAt[key] = nil return d end
        logOnce("nodirecthealth:" .. key, "Health isn't linked on " .. (key:match("[^%.]+$") or key) .. ", looking for it another way")
    end
    local now = os.clock()
    if attrMissAt[key] and now - attrMissAt[key] < 2 then return nil end
    local best, bestMax = nil, -1
    for _, s in ipairs(Feed.under("ArchonHealthAttributeSet", key)) do
        local m = readNum(s, "MaxHealth") or 0
        if m > bestMax then best, bestMax = s, m end
    end
    if best then attrSets[key] = best attrMissAt[key] = nil else attrMissAt[key] = now end
    return best
end

local staggers, staggerMissAt = {}, {}

local noStagger = {}
local function staggerFor(key, b)
    local s = staggers[key]
    if valid(s) then return s end
    staggers[key] = nil
    if noStagger[key] then return nil end
    if b then
        local okS, d = pcall(function() return b.staggerable_bpc end)
        if okS and d ~= nil then
            if valid(d) then staggers[key] = d staggerMissAt[key] = nil return d end
            noStagger[key] = true
            return nil
        end
        logOnce("nodirectstagger:" .. key, "Stagger isn't linked on " .. (key:match("[^%.]+$") or key) .. ", looking for it another way")
    end
    local now = os.clock()
    if staggerMissAt[key] and now - staggerMissAt[key] < 5 then return nil end
    local c = Feed.under("staggerable_bpc_C", key)[1]
    staggers[key] = c
    staggerMissAt[key] = not c and now or nil
    return c
end

local function readBool(obj, prop)
    local ok, v = pcall(function() return obj[prop] end)
    if ok and type(v) == "boolean" then return v end
    return nil
end

local function updateStagger(e, key, now, b)
    local c = staggerFor(key, b)
    local cur = c and readNum(c, "CurrentStaggerHealth")
    local mx = c and readNum(c, "CurrentStaggerMaxHealth")
    if not (cur and mx and mx > 0 and mx < 1e7) or readBool(c, "FinishedStaggerStages") then
        e.sgFill, e.sgMax, e.sgHoldAt = 0, 0, nil
        return
    end
    cur = math.max(0, math.min(cur, mx))
    local stage = readNum(c, "CurrentStaggerStage")
    local stunned = stage and e.sgStage and stage > e.sgStage
    if stunned and not e.sgHoldAt then
        e.sgHoldAt = now
        log(string.format("%s is stunned (stagger stage %s, %.0f / %.0f)", tostring(e.id), tostring(stage), cur, mx))
    end
    if stage then e.sgStage = stage end

    if e.sgHoldAt then
        local last = e.sgLast or cur
        local reset = cur >= mx - 0.5
        local hitAgain = cur > 0.5 and cur < last - math.max(1, mx * 0.01)
        if (reset or hitAgain) and now - e.sgHoldAt > 0.6 then
            log(string.format("%s is building stagger again after %.1f s (%s)", tostring(e.id), now - e.sgHoldAt,
                reset and "count reset" or "stagger landed"))
            e.sgHoldAt = nil
        end
    end
    e.sgLast = cur
    e.sgMax = mx
    e.sgFill = e.sgHoldAt and 0 or (1 - cur / mx)
end

local function idOf(key)
    local cls = (key and key:match("^(%S+)")) or "behemoth"
    cls = cls:lower():gsub("_c$", ""):gsub("_bp$", "")
    return (cls:gsub("[^%w_]", ""))
end

local function prettyName(id)
    local n = id:gsub("_beta$", ""):gsub("_", " ")
    n = n:gsub("(%a)(%w*)", function(a, b) return a:upper() .. b end)
    return (n:gsub("[^%w _%-]", ""))
end

local entries, order = {}, {}
local lastKnown = {}
local engCount = 0
local START_TRAIL_SECONDS = 1.5
local tracked = {}

local function isClone(id) return ("_" .. tostring(id) .. "_"):find("_clone_", 1, true) ~= nil end
function Feed.skipId(id) return isClone(id) or tostring(id):find("^dummy_") ~= nil end

local function oldestBar(clonesOnly)
    local oldest, oldestAt = nil, os.clock() - 3
    for _, k in ipairs(order) do
        local e = entries[k]
        if e and (not clonesOnly or isClone(e.id)) then
            local at = e.changedAt or 0
            if at <= oldestAt then oldest, oldestAt = k, at end
        end
    end
    return oldest
end

local drop
local function engage(key, hp, mx)
    local id = idOf(key)
    local clone = isClone(id)
    while #order >= MAX_BARS do
        local victim = oldestBar(true)
        if not victim and not clone then victim = oldestBar(false) end
        if not victim then
            logOnce("noslot:" .. key, "Max bars reached, no room for " .. id)
            return
        end
        log("Max bars reached, dropping the one that's been quiet the longest (" .. tostring(idOf(victim)) .. ")")
        drop(victim)
    end
    local from = lastKnown[key] or mx
    lastKnown[key] = nil
    entries[key] = {key = key, id = id, name = prettyName(id),
                    hp = hp, mx = mx, shield = 0, peak = 0, deadAt = nil, changedAt = os.clock(),
                    from = from, engagedAt = os.clock(), eng = engCount + 1}
    engCount = engCount + 1
    order[#order + 1] = key
    log(string.format("Now tracking %s (%.0f / %.0f health)", id, hp, mx))
end

drop = function(key)
    local e = entries[key]
    if e and not e.deadAt and e.hp > 0 then lastKnown[key] = e.hp end
    entries[key] = nil
    for i = #order, 1, -1 do
        if order[i] == key then table.remove(order, i) end
    end
end

local lastBody, lastWriteAt = nil, -100
local function writeBars(now)
    local shown = {}
    for _, wantClone in ipairs({false, true}) do
        for i = math.max(1, #order - MAX_BARS + 1), #order do
            local e = entries[order[i]]
            if e and isClone(e.id) == wantClone then shown[#shown + 1] = e end
        end
    end
    local list = {}
    for _, e in ipairs(shown) do
        local parts = ""
        if e.parts and #e.parts > 0 then
            local pl = {}
            for _, p in ipairs(e.parts) do
                local leg = (p.leg and ',"leg":1' or "") .. (p.est and ',"est":1' or "")
                if p.hp and p.mx then
                    pl[#pl + 1] = string.format('{"n":"%s","hp":%.0f,"max":%.0f,"broken":%d%s}', p.n, p.hp, p.mx, p.broken and 1 or 0, leg)
                else
                    pl[#pl + 1] = string.format('{"n":"%s","broken":%d%s}', p.n, p.broken and 1 or 0, leg)
                end
            end
            parts = ',"parts":[' .. table.concat(pl, ",") .. "]"
        end
        list[#list + 1] = string.format(
            '{"id":"%s","name":"%s","hp":%.0f,"max":%.0f,"shield":%.0f,"shieldMax":%.0f,"sgFill":%.3f,"sgMax":%.0f,"rage":%d,"aether":%d,"from":%.0f,"eng":%d%s}',
            e.id, e.name, math.max(e.hp, 0), e.mx, e.shield, e.peak, e.sgFill or 0, e.sgMax or 0,
            e.rage and 1 or 0, e.aether and 1 or 0,
            (e.from and e.engagedAt and now - e.engagedAt < START_TRAIL_SECONDS) and e.from or 0, e.eng or 0, parts)
    end
    local body = table.concat(list, ",")
    if body == lastBody and (#list == 0 or now - lastWriteAt < HEARTBEAT) then return end
    if not Feed.put("bars", string.format('{"v":2,"time":%d,"bars":[%s]}', os.time(), body)) then return end
    lastBody, lastWriteAt = body, now
    logOnce("writing", Feed.pipe and string.format("Sending bars through the overlay pipe, up to %d times a second", Feed.rate) or "Writing bars to " .. OutFile)
end

local partComps = {}
local partSettingAt = -100

local HIDE_EXTRA = true

local function isExtraPart(n)
    if not HIDE_EXTRA then return false end
    n = tostring(n):lower()
    return n:sub(1, 6) == "quills" or n:sub(-4) == "vent" or n:sub(-4) == "vine" or n == "horns" or n == "antlers" or n == "tailgem"
end

local function isFakePart(key, n)
    local id, nm = idOf(key), tostring(n):lower()
    if id:find("scissors", 1, true) and (nm:sub(1, 7) == "tailgem" or nm:sub(-4) == "wing") then return true end
    if id:find("funguy", 1, true) and nm == "head" then return true end
    return id:find("electroquill", 1, true) ~= nil and (nm:sub(1, 6) == "quills" or nm == "headleft")
end

local function refreshPartSetting(now)
    if now - partSettingAt < 5 then return end
    partSettingAt = now
    local s = Feed.readSettings()
    if not s or next(s) == nil then return end
    Feed.applyNums(s, false)
    PART_BARS = Feed.flag(s, "part_bars", false, true)
    HUNT_STATS = Feed.flag(s, "hunt_stats", true, true)
    local hq = Feed.flag(s, "hide_additional_parts", true, true)
    if hq ~= HIDE_EXTRA then
        HIDE_EXTRA = hq
        partComps = {}
        for _, e in pairs(entries) do e.pst = nil end
    end
end

local function partLabel(p)
    local ok, n = pcall(function() return p.PartName:ToString() end)
    n = (ok and type(n) == "string") and n:gsub("[^%w _%-]", "") or ""
    if n ~= "" and n ~= "None" then return n end
    return "Part"
end

local function isLeg(p)
    local ok, c = pcall(function() return p.PartPreset end)
    if not ok or not c or not valid(c) then return false end
    local n = ((nameOf(c) or ""):match("([^%.%s]+)$")) or ""
    return n:lower():sub(1, 4) == "leg_"
end

local function cantBreak(p)
    if (readNum(p, "RatioOfBehemothHealth") or 0) >= 1 then return true end
    local ok, n = pcall(function() return p.PartBreakData:GetArrayNum() end)
    return ok and type(n) == "number" and n < 2
end

function Feed.keepPart(key, p, n)
    return not (isExtraPart(n) or isFakePart(key, n) or readBool(p, "PartIsHidden") == true or cantBreak(p))
end

local function partsFor(key, b)
    local now = os.clock()
    local list = partComps[key]
    if list then
        local ok = true
        for _, c in ipairs(list) do if not valid(c.obj) then ok = false break end end
        if ok and (#list > 0 or now - list.at < ((list.tries or 0) < 3 and 5 or 30)) then return list end
    end
    local tries = list and #list == 0 and (list.tries or 0) + 1 or 0
    local raw = {}
    pcall(function()
        b.MonsterParts:ForEach(function(i, elem)
            local p = elem:get()
            if valid(p) then raw[#raw + 1] = p end
        end)
    end)
    if #raw == 0 then raw = Feed.under("monsterpart_bpc_C", key) end
    list = {at = now, tries = tries}
    for _, p in ipairs(raw) do
        local n = partLabel(p)
        if Feed.keepPart(key, p, n) then
            local okLeg, leg = pcall(isLeg, p)
            list[#list + 1] = {obj = p, name = n, leg = okLeg and leg == true, pk = nameOf(p)}
        end
    end
    partComps[key] = list
    return list
end

local function linkPartActors(list)
    local now = os.clock()
    if list.searchAt and now - list.searchAt < (list.searchGap or 2) then return end
    list.searchAt = now
    local byComp = {}
    for _, c in ipairs(list) do
        if not valid(c.actor) then local n = nameOf(c.obj) if n then byComp[n] = c end end
    end
    if next(byComp) == nil then return end
    local all = {}
    for _, cls in ipairs({"monster_part_ability_actor_bp_C", "MonsterPartActor"}) do
        for _, a in ipairs(FindAllOf(cls) or {}) do all[#all + 1] = a end
    end
    local matched = 0
    for _, a in ipairs(all) do
        if valid(a) then
            local comp
            pcall(function() comp = a.MonsterPartComponent end)
            local cn = comp and valid(comp) and nameOf(comp)
            local c = cn and byComp[cn]
            if c then c.actor = a matched = matched + 1 end
        end
    end
    list.searchGap = matched > 0 and 2 or math.min((list.searchGap or 2) * 2, 30)
end

Feed.hostFile = DataDir and (DataDir .. "\\parts.txt")
if Feed.hostFile then os.remove(Feed.hostFile) end

local function updateParts(e, key, b)
    if not PART_BARS or Feed.skipId(e.id) then e.parts = nil return end
    if e.deadAt then return end
    e.pst = e.pst or {}
    local out = {}
    local now = os.clock()
    local plist = partsFor(key, b)
    for _, c in ipairs(plist) do
        if not valid(c.actor) then
            local okA, a = pcall(function() return c.obj.MonsterPartActor end)
            c.actor = (okA and valid(a)) and a or nil
        end
    end
    local okL, errL = pcall(linkPartActors, plist)
    if not okL then logOnce("partlink", "Part actor search failed: " .. tostring(errL)) end
    for i, c in ipairs(plist) do
        local src, hp, mx = "part actor", nil, nil
        local direct = not c.skipAt or now - c.skipAt >= 5
        if direct then
            if c.actor then
                hp, mx = partSetHealth(c.actor, c)
                src = "part set"
            end
            c.skipAt = not (hp and mx and mx > 0) and now or nil
        end
        if not (hp and mx and mx > 0) then
            local ratio = readNum(c.obj, "RatioOfBehemothHealth")
            if ratio and ratio > 0 and e.mx and e.mx > 0 then
                hp, mx, src = ratio * e.mx, ratio * e.mx, "estimate"
            end
        end
        local hasHp = hp and mx and mx > 0
        local pk = c.pk or i
        local st = e.pst[pk]
        if not st then
            st = {}
            e.pst[pk] = st
        end
        local stage = readNum(c.obj, "CurrentBreakStage")
        if not st.broken then
            local why
            if stage and st.stage and stage > st.stage then why = string.format("stage %d -> %d", st.stage, stage)
            elseif hasHp and src ~= "estimate" and st.hp and st.hp > 0 and hp <= 0 then why = "health 0" end
            if why then
                st.broken = true
                log(string.format("%s broke on %s (%s)", c.name, tostring(e.id), why))
            end
        end
        if hasHp then st.hp = hp end
        st.stage = stage or st.stage
        out[#out + 1] = {n = c.name, hp = hasHp and math.max(hp, 0) or nil, mx = hasHp and mx or nil, broken = st.broken == true, leg = c.leg,
                         est = not (hasHp and src ~= "estimate")}
    end
    e.parts = out
end

local function updateEntry(key, b, hp, mx, s, now)
    local e = entries[key]
    if e then
        if hp < e.hp - 0.01 or (e.rawShield ~= nil and s < e.rawShield - 0.01) then e.changedAt = now end
        e.rawShield = s
        e.hp, e.mx = hp, mx
        if s > 0.5 then
            e.shield = s
            e.peak = math.max(e.peak, s)
        else
            e.shield, e.peak = 0, 0
        end
        if hp <= 0 and not e.deadAt then e.deadAt = now end
        updateStagger(e, key, now, b)
        updateParts(e, key, b)
        e.rage = hp > 0 and readBool(b, "InRageState") == true
        e.aether = hp > 0 and readBool(b, "AetherCharged") == true
    end
end

local copyChecked, playedCopy = false, false
local function isPlayedCopy()
    if not copyChecked then
        copyChecked = true
        local ok, n = pcall(function() return #(FindAllOf("LocalPlayer") or {}) end)
        playedCopy = ok and n ~= nil and n > 0
        if not playedCopy then log("No local player in this copy; stopping bar updates here")
        elseif MP_TEST then log("MP test: this copy has a local player (your game window)") end
    end
    return playedCopy
end

local hostParts = {}

local function writeHostParts(now)
    local lines = {"H"}
    for k, h in pairs(hostParts) do
        local gone = now - h.at > math.max(60, IDLE_DROP) or not valid(h.b)
        local bmx = 0
        if not gone then
            local a = attrFor(k, h.b)
            local hp = a and readNum(a, "CurrentHealth")
            bmx = a and readNum(a, "MaxHealth") or 0
            gone = hp ~= nil and hp <= 0
        end
        if gone then hostParts[k] = nil
        else
            for _, p in ipairs(h.parts) do
                lines[#lines + 1] = string.format("%s|%s|%.0f|%.0f|%.0f", h.id, p.n, p.hp, p.mx, bmx)
            end
        end
    end
    Feed.put("host", table.concat(lines, "\t"))
end

local function onHostDamage(b)
    local now = os.clock()
    refreshPartSetting(now)
    if not PART_BARS then return end
    if not valid(b) then return end
    local key = nameOf(b)
    if not key or Feed.skipId(idOf(key)) then return end
    local h = hostParts[key]
    if h and now - h.at < 0.5 then return end
    local list = {}
    pcall(function()
        b.MonsterParts:ForEach(function(i, elem)
            local p = elem:get()
            local n = valid(p) and partLabel(p)
            if n and Feed.keepPart(key, p, n) then
                local a, hp, mx
                pcall(function() a = p.MonsterPartActor end)
                if valid(a) then
                    hp, mx = partSetHealth(a)
                    if hp and mx and mx > 0 then list[#list + 1] = {n = n, hp = math.max(hp, 0), mx = mx} end
                end
            end
        end)
    end)
    local id = idOf(key)
    hostParts[key] = {id = id, at = now, parts = list, b = b}
    writeHostParts(now)
end

local StatsFile = DataDir and (DataDir .. "\\hunt-stats.ini")
local PlayerFile = DataDir and (DataDir .. "\\hunt-stats-player.txt")
local STAT_FLUSH_EVERY = 5
local WEAPON_KEYS = {"Hammer", "Axe", "Sword", "ChainBlades", "WarPike", "Repeaters", "AetherStrikers", "Bow"}
local STAT_KEYS = {"damage", "core_damage", "part_damage", "stagger_damage", "wound_damage", "biggest_hit", "kills", "fauna_kills", "gatherables", "patrol_chests",
                   "parts_broken", "staggers", "interrupts", "wounds", "perfect_dodges", "deaths", "bounties",
                   "heal_received", "damage_taken", "procs", "procs_blaze", "procs_frost", "procs_shock",
                   "procs_terra"}
local STAT_IS_MAX = {biggest_hit = true}
local KILLS_SECTION = "Behemoths"

local function weaponKeyOf(ps)
    local ok, w = pcall(function() return ps.Weapon end)
    if ok and type(w) == "number" and WEAPON_KEYS[w] then return WEAPON_KEYS[w] end
    return "Unknown"
end

local function isPlayerState(o)
    if not valid(o) then return false end
    local okC, cls = pcall(function() return o:GetClass():GetFName():ToString() end)
    if not okC or not cls then return false end
    cls = cls:lower()
    return cls:find("player_state", 1, true) ~= nil or cls:find("playerstate", 1, true) ~= nil
end

local function statsPlayerState(obj)
    local o = obj
    for _ = 1, 8 do
        if not valid(o) then return nil end
        if isPlayerState(o) then return o end
        local okP, ps = pcall(function() return o.PlayerState end)
        if okP and valid(ps) then return ps end
        local okO, outer = pcall(function() return o:GetOuter() end)
        if not okO then return nil end
        o = outer
    end
    return nil
end

local function playerNameOf(ps)
    local ok, n = pcall(function() return ps.PlayerNamePrivate:ToString() end)
    if ok and type(n) == "string" and n ~= "" then return n end
    return nil
end

local writtenName, nameCheckAt = nil, -100
local function notePlayerName(pc, now)
    if not PlayerFile or now - nameCheckAt < 10 then return end
    nameCheckAt = now
    local okP, ps = pcall(function() return pc.PlayerState end)
    local name = okP and valid(ps) and playerNameOf(ps)
    if not name or name == writtenName then return end
    local f = io.open(PlayerFile, "w")
    if not f then logOnce("statsname", "Hunt stats: couldn't write " .. PlayerFile) return end
    f:write(name)
    f:close()
    writtenName = name
    log("Hunt stats: saved your player name so only your own stats are counted")
end

local myName, myNameAt = nil, -100
local isMeCache = {}
local function isMe(ps)
    local now = os.clock()
    if now - myNameAt > (myName and 30 or 5) then
        myNameAt = now
        local f = PlayerFile and io.open(PlayerFile, "r")
        local n = f and f:read("*l")
        if f then f:close() end
        n = n and n:gsub("^%s+", ""):gsub("%s+$", "")
        if n == "" then n = nil end
        myName, isMeCache = n, {}
    end
    if not myName then return false end
    local key = tostring(addressOf(ps) or 0) .. ":" .. tostring(readNum(ps, "PlayerId") or "")
    local cached = isMeCache[key]
    if cached ~= nil then return cached end
    local name = playerNameOf(ps)
    local result = (name ~= nil) and (name == myName)
    if name ~= nil then isMeCache[key] = result end
    return result
end

local function readStatsFile()
    local t = {}
    if not StatsFile then return t end
    if not fileExists(StatsFile) and fileExists(StatsFile .. ".bak") then os.rename(StatsFile .. ".bak", StatsFile) end
    local f, err, code = io.open(StatsFile, "r")
    if not f then
        if code == 2 then return t end
        return nil, err
    end
    local sec
    for line in f:lines() do
        local name = line:match("^%s*%[([^%]]+)%]")
        if name then
            sec = name
            t[sec] = t[sec] or {}
        elseif sec then
            local k, v = line:match("^%s*([%w_]+)%s*=%s*([%d%.]+)")
            if k then t[sec][k] = tonumber(v) end
        end
    end
    f:close()
    return t
end

local pendingStats, statsDirty, lastStatsFlush = {}, false, 0
local pendingSince = nil
local ResetFile = DataDir and (DataDir .. "\\hunt-stats-reset.txt")
local handledReset = 0
local COPY_ID = (tostring({}):gsub("%W", "")) .. tostring(os.time())
local LockFile = StatsFile and (StatsFile .. ".lock")

local function lockStats()
    local mine = StatsFile .. "." .. COPY_ID .. ".lk"
    for attempt = 1, 2 do
        local f = io.open(mine, "w")
        if not f then return false end
        f:write(tostring(os.time()))
        f:close()
        if os.rename(mine, LockFile) then return true end
        os.remove(mine)
        local lf = io.open(LockFile, "r")
        if not lf then return false end
        local at = tonumber(lf:read("*l") or "")
        lf:close()
        if attempt == 2 or (at and os.time() - at <= 30) then return false end
        os.remove(LockFile)
    end
    return false
end

local waitFailedAt = -100
local function waitLock(force)
    local locked = lockStats()
    if locked or not force then return locked end
    if os.clock() - waitFailedAt < 30 then return false end
    local stopAt = os.clock() + 0.05
    while not locked and os.clock() < stopAt do
        local nextTry = os.clock() + 0.005
        while os.clock() < nextTry do end
        locked = lockStats()
    end
    if not locked then waitFailedAt = os.clock() end
    return locked
end

local function flushStats(force, wait)
    if not statsDirty or not StatsFile then return end
    local now = os.clock()
    if not force and now - lastStatsFlush < STAT_FLUSH_EVERY then return end
    lastStatsFlush = now
    if not waitLock(wait) then
        if force then logOnce("statslock", "Hunt stats: couldn't lock " .. tostring(LockFile) .. ", will retry") end
        return
    end
    local function unlock() os.remove(LockFile) end
    if ResetFile then
        local rf = io.open(ResetFile, "r")
        if rf then
            local resetAt = tonumber(((rf:read("*l") or ""):match("%d+")))
            rf:close()
            if resetAt and resetAt > handledReset then
                handledReset = resetAt
                if pendingSince and resetAt >= pendingSince then
                    pendingStats, statsDirty, pendingSince = {}, false, nil
                    unlock()
                    log("Hunt stats reset; unsaved stats have been discarded")
                    return
                end
            end
        end
    end
    local okT, t, readErr = pcall(readStatsFile)
    if not okT then t, readErr = nil, t end
    if not t then
        unlock()
        logOnce("statsread", "Hunt stats: couldn't read " .. StatsFile .. " (" .. tostring(readErr) .. "), keeping the new stats to save later")
        return
    end
    for w, p in pairs(pendingStats) do
        t[w] = t[w] or {}
        for k, v in pairs(p) do
            if STAT_IS_MAX[k] then t[w][k] = math.max(t[w][k] or 0, v)
            else t[w][k] = (t[w][k] or 0) + v end
        end
    end
    local kt = t[KILLS_SECTION] or {}
    t[KILLS_SECTION] = nil
    for _, s in pairs(t) do
        for k, v in pairs(s) do
            if k:sub(1, 5) == "kill_" then kt[k] = (kt[k] or 0) + v s[k] = nil end
        end
        s.damage = (s.core_damage or 0) + (s.part_damage or 0) + (s.stagger_damage or 0) + (s.wound_damage or 0)
    end
    local order = {}
    for _, w in ipairs(WEAPON_KEYS) do if t[w] then order[#order + 1] = w end end
    local extra = {}
    for w in pairs(t) do
        local known = false
        for _, k in ipairs(WEAPON_KEYS) do if k == w then known = true break end end
        if not known then extra[#extra + 1] = w end
    end
    table.sort(extra)
    for _, w in ipairs(extra) do order[#order + 1] = w end
    local out = {"; Dauntless Companion - lifetime hunt stats, one section per weapon type.",
                 "; Written by the mod while Hunt Stats is on. Delete this file (game closed) to reset your stats.", ""}
    for _, w in ipairs(order) do
        out[#out + 1] = "[" .. w .. "]"
        for _, k in ipairs(STAT_KEYS) do out[#out + 1] = string.format("%s = %.0f", k, t[w][k] or 0) end
        local wk = {}
        for k, v in pairs(t[w]) do if k:sub(1, 6) == "wkill_" and v > 0 then wk[#wk + 1] = k end end
        table.sort(wk)
        for _, k in ipairs(wk) do out[#out + 1] = string.format("%s = %.0f", k, t[w][k]) end
        out[#out + 1] = ""
    end
    local kills = {}
    for k, v in pairs(kt) do if v > 0 then kills[#kills + 1] = k end end
    if #kills > 0 then
        table.sort(kills)
        out[#out + 1] = "[" .. KILLS_SECTION .. "]"
        for _, k in ipairs(kills) do out[#out + 1] = string.format("%s = %.0f", k, kt[k]) end
        out[#out + 1] = ""
    end
    local tmp = StatsFile .. "." .. COPY_ID .. ".tmp"
    local f = io.open(tmp, "w")
    if not f then unlock() logOnce("statswrite", "Hunt stats: couldn't write " .. tmp) return end
    local okW, errW = f:write(table.concat(out, "\n"))
    local okC, errC = f:close()
    if not okW or not okC then
        os.remove(tmp)
        unlock()
        logOnce("statswrite", "Hunt stats: couldn't write " .. tmp .. ": " .. tostring(errW or errC))
        return
    end
    local bak = StatsFile .. ".bak"
    os.remove(bak)
    local hadOld = fileExists(StatsFile)
    local okB, errB = true, nil
    if hadOld then okB, errB = os.rename(StatsFile, bak) end
    local okR, errR = false, errB
    if okB then okR, errR = os.rename(tmp, StatsFile) end
    if not okR then
        if hadOld and okB then os.rename(bak, StatsFile) end
        os.remove(tmp)
        unlock()
        logOnce("statsrename", "Hunt stats: couldn't save " .. StatsFile .. ": " .. tostring(errR))
        return
    end
    os.remove(bak)
    unlock()
    pendingStats, statsDirty, pendingSince = {}, false, nil
    logOnce("statssaved", "Hunt stats: saving to " .. StatsFile)
end

local mpPlayers = {}
local function mpNote(ps, mine)
    if not MP_TEST then return end
    local id = tostring(readNum(ps, "PlayerId") or addressOf(ps) or "?")
    local c = mpPlayers[id]
    if not c then
        c = {name = playerNameOf(ps) or "unreadable", counted = 0, skipped = 0}
        mpPlayers[id] = c
        log(string.format("MP test: new player in hunt: %s (id %s), counted as you: %s", c.name, id, mine and "yes" or "no"))
    end
    if mine then c.counted = c.counted + 1 else c.skipped = c.skipped + 1 end
end

local function mpSummary()
    if not MP_TEST then return end
    local n = 0
    for id, c in pairs(mpPlayers) do
        n = n + 1
        log(string.format("MP test: hunt ended: %s (id %s): %d events counted, %d skipped", c.name, id, c.counted, c.skipped))
    end
    log("MP test: players seen in this hunt: " .. n)
end

local function addStatFor(ps, key, amount, saveNow)
    refreshPartSetting(os.clock())
    if not HUNT_STATS then return end
    local mine = isMe(ps)
    mpNote(ps, mine)
    if not mine then return end
    local w = weaponKeyOf(ps)
    local p = pendingStats[w]
    if not p then p = {} pendingStats[w] = p end
    if STAT_IS_MAX[key] then
        if amount > (p[key] or 0) then p[key] = amount end
    else
        p[key] = (p[key] or 0) + amount
    end
    statsDirty = true
    if not pendingSince then pendingSince = os.time() end
    flushStats(saveNow)
end

local function addStat(obj, key, amount, saveNow)
    local ps = statsPlayerState(obj)
    if not ps then logOnce("statsnops:" .. key, "Hunt stats: couldn't tell which player a " .. key .. " event belonged to") return end
    addStatFor(ps, key, amount, saveNow)
end

local inDojo
do
    local dojo = nil
    inDojo = function(self)
        if dojo ~= nil then return dojo end
        local ok, o = pcall(function() return self:get() end)
        local n = ok and valid(o) and nameOf(o)
        if not n then return false end
        n = n:lower()
        if not n:find("/maps/", 1, true) then return false end
        dojo = n:find("/maps/islands/dojo/", 1, true) ~= nil
        return dojo
    end
end

local statsMisc = {pending = {}, hitter = {}, window = 0.1, faunaAt = -100}
function statsMisc.noteHitter(b, entries)
    if not HUNT_STATS then return end
    entries:ForEach(function(i, elem)
        local ps = playerStateOf(elem:get().SourceActor)
        if ps then
            statsMisc.hitter[addressOf(b) or 0] = ps
            return true
        end
    end)
end
function statsMisc.commit(ps, hk, b)
    local core = statsMisc.pending[hk].total
    statsMisc.pending[hk] = nil
    local part, wound, stag = 0, 0, 0
    if b then part, wound, stag = b.Total or 0, b.Exposed or 0, b.Stagger or 0 end
    if core > 0 then addStatFor(ps, "core_damage", core) end
    if part > 0 then addStatFor(ps, "part_damage", part) end
    if stag > 0 then addStatFor(ps, "stagger_damage", stag) end
    if wound > 0 then addStatFor(ps, "wound_damage", wound) end
    addStatFor(ps, "biggest_hit", math.max(core, part))
end
function statsMisc.commitAll()
    for hk, p in pairs(statsMisc.pending) do
        if valid(p.ps) then statsMisc.commit(p.ps, hk) else statsMisc.pending[hk] = nil end
    end
end

local function onFaunaKilled(self, guid, killer)
    local okK, k = pcall(function() return killer:get() end)
    if not okK or not valid(k) then return end
    if os.clock() - statsMisc.faunaAt < 0.2 then return end
    local ps = statsPlayerState(k)
    if ps then addStatFor(ps, "fauna_kills", 1) end
end

local GATHER_KINDS = {
    gatherable_common_01_C = "gatherables",
    gatherable_special_01_C = "gatherables",
    gatherable_pylon_01_C = "gatherables",
    gatherable_defense_01_C = "gatherables",
    gatherable_healing_01_C = "gatherables",
    gatherable_damage_01_C = "gatherables",
    gatherable_speed_01_C = "gatherables",
    gatherable_weapon_01_C = "gatherables",
    gatherable_patrol_chest_01_C = "patrol_chests",
}
local function onGatherRewards(self, pc)
    local okS, g = pcall(function() return self:get() end)
    if not okS or not valid(g) then return end
    local okN, cls = pcall(function() return g:GetClass():GetFName():ToString() end)
    if not okN then return end
    local key = GATHER_KINDS[cls]
    if not key then return end
    local okP, p = pcall(function() return pc:get() end)
    if not okP or not valid(p) then return end
    local ps = statsPlayerState(p)
    if ps then addStatFor(ps, key, 1) end
end

statsMisc.fauna = {path = "/Game/_shared/blueprints/components/creature_telemetry_bpc.creature_telemetry_bpc_C:POSTCreatureKilledEvent",
                   fn = onFaunaKilled, key = "fauna", what = "a fauna kill", done = "fauna kills", tryAt = -100}
statsMisc.gather = {path = "/Game/Blueprints/Gatherables/gatherable_item_base_bp.gatherable_item_base_bp_C:GiveGatherableRewards",
                    fn = onGatherRewards, key = "gather", what = "a pickup", done = "pickups", tryAt = -100}
local function hookLate(h, force)
    if h.hooked or not HUNT_STATS then return h.hooked == true end
    local now = os.time()
    if not force and now - h.tryAt < 3 then return false end
    h.tryAt = now
    local ok = pcall(function()
        RegisterHook(h.path, function(...)
            if isPlayedCopy() or inDojo(...) then return end
            local okE, e = pcall(h.fn, ...)
            if not okE then logOnce("statserr:" .. h.key, "Hunt stats: something went wrong counting " .. h.what .. ": " .. tostring(e)) end
        end)
    end)
    if ok then
        h.hooked = true
        log("Hunt stats: " .. h.done .. " hooked")
    end
    return h.hooked == true
end

local PROC_ELEMENTS = {[1] = "blaze", [2] = "frost", [3] = "shock", [6] = "terra"}
local elemZeroAt = {}
local function onElementalHealth(self, element, maxHealth, current)
    local okB, b = pcall(function() return self:get() end)
    if not okB or not valid(b) then return end
    local okE, el = pcall(function() return element:get() end)
    local okC, cur = pcall(function() return current:get() end)
    if not okE or not okC or type(el) ~= "number" or type(cur) ~= "number" then return end
    local addr = addressOf(b) or 0
    if cur <= 0 then elemZeroAt[addr] = os.clock() return end
    if cur <= 1 then return end
    local z = elemZeroAt[addr]
    if z and os.clock() - z < 1 then return end
    local name = PROC_ELEMENTS[el]
    if not name then logOnce("procel:" .. tostring(el), "Hunt stats: unknown status element " .. tostring(el)) return end
    local ps = statsMisc.hitter[addr]
    if not ps or not valid(ps) then logOnce("statsnops:procs", "Hunt stats: couldn't tell who caused an elemental status") return end
    addStatFor(ps, "procs", 1)
    addStatFor(ps, "procs_" .. name, 1)
end

local STAT_HOOKS = {
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordPlayerDamageExecution", function(self, exec)
        hookLate(statsMisc.fauna)
        hookLate(statsMisc.gather)
        local e = exec:get()
        local ps = statsPlayerState(self:get())
        if not ps then return end
        local function num(v) return (type(v) == "number" and v > 0) and v or 0 end
        local hk, now = addressOf(ps) or 0, os.clock()
        local p = statsMisc.pending[hk]
        local fresh = p and now - p.at <= statsMisc.window
        if num(e.TotalElemental) + num(e.TotalPhysical) + num(e.Exposed) + num(e.Stagger) > 0 then
            if p then statsMisc.commit(ps, hk, e) end
            return
        end
        local total = num(e.Total)
        if total <= 0 then return end
        if fresh then
            if total > p.total then p.total = total end
            return
        end
        if p then statsMisc.commit(ps, hk) end
        statsMisc.pending[hk] = {total = total, at = now, ps = ps}
    end},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordBehemothStaggered", function(self, behemoth, wasInterrupt)
        local okI, interrupt = pcall(function() return wasInterrupt:get() end)
        addStat(self:get(), (okI and interrupt == true) and "interrupts" or "staggers", 1, true)
    end},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordBehemothPartBroken", function(self) addStat(self:get(), "parts_broken", 1, true) end},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordBehemothPartExposed", function(self) addStat(self:get(), "wounds", 1) end},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordEnterBleedOut", function(self) addStat(self:get(), "deaths", 1, true) end},
    {"/Script/Archon.BountyComponent:ServerClaimBounty", function(self) addStat(self:get(), "bounties", 1, true) end},
    {"/Script/Archon.MasteryComponent:OnBehemothKilled", function(self, behemoth)
        local obj = self:get()
        local ps = statsPlayerState(obj)
        local okB, b = pcall(function() return behemoth:get() end)
        local full = okB and valid(b) and nameOf(b)
        local id = full and idOf(full)
        if not (id and Feed.skipId(id)) then addStat(obj, "kills", 1) end
        local deadAddr = okB and valid(b) and addressOf(b)
        if deadAddr then elemZeroAt[deadAddr], statsMisc.hitter[deadAddr] = nil, nil end
        if ps and id and id ~= "" and not Feed.skipId(id) then
            addStatFor(ps, "kill_" .. id, 1)
            addStatFor(ps, "wkill_" .. id, 1)
        end
        flushStats(true)
    end},
    {"/Script/Archon.ArchonInteractionUserComponent:ServerStartInteraction", function() hookLate(statsMisc.gather, true) end},
    {"/Script/Archon.PlayerExperienceComponent:HandleCreatureKilled", function(self, creature)
        if statsMisc.fauna.hooked then return end
        local okC, c = pcall(function() return creature:get() end)
        if not (okC and valid(c)) or behemothByClass(c) ~= false then return end
        if hookLate(statsMisc.fauna, true) then statsMisc.faunaAt = os.clock() end
        local ps = statsPlayerState(self:get())
        if ps then addStatFor(ps, "fauna_kills", 1) end
    end},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordHealReceived", function(self, source, sourceObject, amount)
        local okA, a = pcall(function() return amount:get() end)
        if not okA or type(a) ~= "number" or a <= 0 then return end
        local okO, o = pcall(function() return sourceObject:get() end)
        local okN, cls = false, nil
        if okO and valid(o) then okN, cls = pcall(function() return o:GetClass():GetFName():ToString() end) end
        if okO and okN and type(cls) == "string" and cls:lower():find("revive", 1, true) then return end
        addStat(self:get(), "heal_received", a)
    end},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordDamageReceived", function(self, source, damage)
        local okD, d = pcall(function() return damage:get() end)
        if okD and type(d) == "number" and d > 0 then addStat(self:get(), "damage_taken", d) end
    end},
    {"/Script/Archon.ArchonBehemoth:SetElementalHealth", onElementalHealth},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordPerfectDodge", function(self) addStat(self:get(), "perfect_dodges", 1) end},
    {"/Script/Archon.ArchonTelemetryComponent_Combat:RecordPlayerMatchResult", function() mpSummary() statsMisc.commitAll() flushStats(true, true) end},
}

local function hookStats()
    if not HUNT_STATS then return end
    local okCount, failed = 0, {}
    for _, h in ipairs(STAT_HOOKS) do
        local path, fn = h[1], h[2]
        local ok, err = pcall(function()
            RegisterHook(path, function(...)
                if isPlayedCopy() or inDojo(...) then return end
                local okE, e = pcall(fn, ...)
                if not okE then logOnce("statserr:" .. path, "Hunt stats: something went wrong in " .. path .. ": " .. tostring(e)) end
            end)
        end)
        if ok then okCount = okCount + 1 else failed[#failed + 1] = path .. " (" .. tostring(err) .. ")" end
    end
    log(string.format("Hunt stats are on (%d of %d events hooked)%s", okCount, #STAT_HOOKS,
        #failed > 0 and ("; could not hook: " .. table.concat(failed, ", ")) or ""))
    hookLate(statsMisc.fauna)
    hookLate(statsMisc.gather)
end

local townPC = nil
local ClearFile = DataDir and (DataDir .. "\\healthbar-clear.txt")
local pendingClear = false
local function clearRequested()
    if not ClearFile then return false end
    local f = io.open(ClearFile, "r")
    if not f then return false end
    f:close()
    os.remove(ClearFile)
    return true
end

local function tick()
    local now = os.clock()
    local pc = getPC(now)
    if not pc then
        if next(entries) ~= nil then
            local n = 0
            for k in pairs(entries) do drop(k) n = n + 1 end
            log(string.format("No local player found; cleared %d bar(s)", n))
            writeBars(now)
        end
        lastKnown = {}
        hitQueue = {}
        return
    end
    local okA, errA = pcall(noAfkTick, pc, now)
    if not okA then logOnce("noafktick", "No AFK Kick failed: " .. tostring(errA)) end
    if now - Feed.clearAt >= 0.2 then
        Feed.clearAt = now
        local okC, asked = pcall(clearRequested)
        if okC and asked then pendingClear = true end
    end
    startOverlay()
    notePlayerName(pc, now)
    if now < settleUntil then return end
    refreshPartSetting(now)

    local where = (nameOf(pc) or ""):lower()
    if where:find("/maps/ramsgate/", 1, true) or where:find("map_loginmenu", 1, true) then
        if pc ~= townPC then
            townPC = pc
            log("In Ramsgate or Main Menu; pausing behemoth searches")
            tracked, lastKnown, partComps = {}, {}, {}
            attrSets, attrMissAt, staggers, staggerMissAt, noStagger = {}, {}, {}, {}, {}
        end
        if next(entries) ~= nil then
            local n = 0
            for k in pairs(entries) do drop(k) n = n + 1 end
            log(string.format("Back in Ramsgate or Main Menu, cleared %d bar(s)", n))
        end
        if next(hitQueue) ~= nil then hitQueue = {} end
        pendingClear = false
        writeBars(now)
        return
    end
    townPC = nil

    if pendingClear then
        pendingClear = false
        local all = {}
        for k in pairs(entries) do all[#all + 1] = k end
        for _, k in ipairs(all) do drop(k) end
        hitQueue = {}
        for _, t in pairs(tracked) do t.hitAt = nil end
        log(string.format("Clear key pressed, cleared %d bar(s)", #all))
    end

    local seen = {}
    local q = hitQueue
    hitQueue = {}
    local done = {}
    for _, comp in ipairs(q) do
        local cn = valid(comp) and nameOf(comp)
        if cn and not done[cn] then
            done[cn] = true
            local b = hitBehemoth(comp)
            local key = b and nameOf(b)
            if key then
                if not tracked[key] then tracked[key] = {obj = b} end
                tracked[key].hitAt = now
            end
        end
    end
    for key, t in pairs(tracked) do
        local b = t.obj
        if valid(b) then
            local a = attrFor(key, b)
            if not a then logOnce("noattr:" .. key, "No health info yet for " .. idOf(key)) end
            local hp = a and readNum(a, "CurrentHealth")
            local mx = a and readNum(a, "MaxHealth")
            if hp and mx and mx > 0 then
                seen[key] = true
                t.missAt = nil
                local s = readNum(a, "CurrentShield") or 0
                if not entries[key] and t.hitAt and hp > 0 then
                    t.hitAt = nil
                    engage(key, hp, mx)
                end
                updateEntry(key, b, hp, mx, s, now)
            elseif entries[key] then
                t.missAt = t.missAt or now
                if now - t.missAt < READ_GRACE then seen[key] = true end
            end
        end
    end
    local gone = {}
    for k, e in pairs(entries) do
        local idle = (not e.deadAt) and (now - (e.changedAt or now) > IDLE_DROP)
        local why
        if not seen[k] then
            why = string.format("not seen (it is gone, or its health could not be read for %.1f s; health was %.0f / %.0f)", READ_GRACE, e.hp, e.mx)
        elseif e.deadAt and now - e.deadAt > math.max(LINGER, 0.5) then
            why = "dead"
        elseif idle then
            why = string.format("no damage for %.0f s", now - e.changedAt)
        end
        if why then
            log(string.format("Removed the bar for %s (%s)", tostring(e.id), why))
            gone[#gone + 1] = k
        end
    end
    for _, k in ipairs(gone) do drop(k) end
    for k, t in pairs(tracked) do
        if not entries[k] and not (t.hitAt and now - t.hitAt < 10) then
            tracked[k] = nil
            attrSets[k], attrMissAt[k], staggers[k], staggerMissAt[k], noStagger[k], partComps[k] = nil, nil, nil, nil, nil, nil
        end
    end

    writeBars(now)
end

local function run()
    local ok, e = pcall(tick)
    if not ok then logOnce("tick", "Something went wrong during an update: " .. tostring(e)) end
end

local nextTickAt = 0
local function onCharacterTick()
    local now = os.clock()
    if now < nextTickAt - TICK_EVERY * 0.25 then return end
    nextTickAt = math.max(nextTickAt, now) + TICK_EVERY
    run()
end

local tickHooked, tickTries = false, 0

local function hookTick(why)
    if tickHooked then return end
    tickTries = tickTries + 1
    local ok, err = pcall(function() RegisterHook(TICK_HOOK, onCharacterTick) end)
    if not ok then
        local ok2, path = pcall(function()
            local o = FindFirstOf(TICK_CLASS)
            if o and o:IsValid() then
                local full = o:GetClass():GetFullName()
                return full and full:match("^%S+%s+(.+)$")
            end
        end)
        if ok2 and path then
            ok, err = pcall(function() RegisterHook(path .. ":ReceiveTick", onCharacterTick) end)
        end
    end
    if ok then
        tickHooked = true
        log("Bar updates are running off the character tick (" .. why .. ")")
    elseif tickTries <= 3 then
        log("Couldn't hook the character tick yet (" .. why .. "): " .. tostring(err) .. ", attempting again on the next loading screen or hit")
    end
end

do
    local okR, errR = pcall(function()
        RegisterHook(RESTART_HOOK, function()
            if not isPlayedCopy() then return end
            local ok, e = pcall(hookTick, "after loading")
            if not ok then logOnce("restart", "Something went wrong hooking the character tick: " .. tostring(e)) end
        end)
    end)
    if not okR then log("Loading screen detection unavailable, the character tick will be hooked on your first hit instead: " .. tostring(errR)) end
end

local okH, errH = pcall(function()
    RegisterHook(HIT_HOOK, function(self, Entries)
        if not isPlayedCopy() then
            local ok, e = pcall(function()
                local comp = self:get()
                local b = valid(comp) and hitBehemoth(comp)
                if not b then return end
                local okP, errP = pcall(statsMisc.noteHitter, b, Entries:get())
                if not okP then logOnce("statshitter", "Hunt stats: couldn't read who hit a behemoth: " .. tostring(errP)) end
                onHostDamage(b)
            end)
            if not ok then logOnce("hostparterr", "Host part health failed: " .. tostring(e)) end
            return
        end
        if not tickHooked and tickTries < 5 then pcall(hookTick, "on a hit") end
        local ok, e = pcall(function() onHits(Entries:get(), self:get()) end)
        if not ok then logOnce("hit", "Couldn't read a hit: " .. tostring(e)) end
    end)
end)
if not okH then log("Couldn't monitor hit events. Health bar display disabled: " .. tostring(errH)) end

do
    local okSt, errSt = pcall(hookStats)
    if not okSt then log("Hunt stats couldn't start: " .. tostring(errSt)) end
end

if NO_AFK_KICK then
    local okA, errA = pcall(function()
        NotifyOnNewObject("/Script/Archon.ArchonGameState", function(gs)
            local ok, e = pcall(noAfkKick, gs)
            if not ok then logOnce("noafkerr", "No AFK Kick failed: " .. tostring(e)) end
        end)
    end)
    if not okA then log("No AFK Kick unavailable: " .. tostring(errA)) end
end

local function noVignette(w)
    if not valid(w) then return end
    if w.VignetteEffectStart ~= 0.0 then w.VignetteEffectStart = 0.0 end
    if w.VignetteSevereEffectStart ~= 0.0 then w.VignetteSevereEffectStart = 0.0 end
    for _, prop in ipairs({ "HealthEffectVignetteColorAndOpacity", "HealthSevereEffectVignetteColorAndOpacity" }) do
        local c = w[prop]
        if c.A ~= 0.0 then w[prop] = { R = c.R, G = c.G, B = c.B, A = 0.0 } end
    end
    logOnce("novig", "No Vignette: low health vignette turned off")
end

if NO_VIGNETTE then
    local okV, errV = pcall(function()
        NotifyOnNewObject("/Script/Archon.HUDLowHealthVignetteWidget", function(w)
            local ok, e = pcall(noVignette, w)
            if not ok then logOnce("novigerr", "No Vignette failed: " .. tostring(e)) end
        end)
    end)
    if not okV then log("No Vignette unavailable: " .. tostring(errV)) end
end

if Feed.bountyReroll then
    local paidAt = -100
    local okB, errB = pcall(function()
        RegisterHook("/Script/Archon.ArchonInventory:ServerConsumeItem", function(self, instanceId, amount, source)
            local okS, src = pcall(function() return source:get():ToString() end)
            if okS and src == "BountyReroll" then paidAt = os.clock() end
        end)
        RegisterHook("/Script/Archon.BountyComponent:ServerDraftBounty", function(self)
            if os.clock() - paidAt > 10 then return end
            paidAt = -100
            local comp = self:get()
            if not valid(comp) then return end
            pcall(function() comp.CurrentDraftChoices:Empty() end)
            pcall(function() comp.CurrentDraftBountyChoices:Empty() end)
            logOnce("reroll", "Bounty Reroll: new bounties drawn")
        end)
    end)
    if not okB then log("Bounty Reroll unavailable: " .. tostring(errB)) end
end

log("v2.6.1 loaded, bars go to " .. (Feed.pipe and string.format("the overlay pipe, up to %d times a second", Feed.rate) or tostring(OutFile))
    .. (AUTO_START_OVERLAY and "  (the mod starts the overlay)" or "  (auto_start_overlay = false: start the overlay yourself)")
    .. (okH and "" or ("  (hit hook failed: " .. tostring(errH) .. ")")))