-- QDCoopShare: 퀸즈 도메인 코옵 공유 애드온 (UE4SS Lua)
--
-- 코옵 모드(Queen's Domain Co-op)가 이미 공유하는 무기, 장비, 강화 재료, 보물, 열쇠에 더해
--   1. 무기 경험치      상대가 얻으면 내 같은 무기에도 들어온다
--   2. 캐릭터 경험치    멀리 떨어져 있어 못 받던 몫만 채운다 (가까이 있을 때는 모드가 이미 둘 다 준다)
--   3. 소모품과 돈      한쪽이 주우면 둘 다 받는다 (상점 거래와 플레이어끼리의 교환은 제외)
--   4. 상자 열쇠        상자를 연 쪽뿐 아니라 상대 열쇠도 없어진다
--
-- 통신: 코옵 모드는 세이브의 NamedSaveData(이름 -> 정수)를 모든 플레이어와 맞춘다. 여기에 "내가 지금까지 얻은 누적량"을
-- 적으면 상대에게 전달된다. 누적량이라 중간 값이 하나 빠져도 다음 값에서 맞춰진다. 코옵 모드의 코드는 쓰지도 바꾸지도 않는다.
--
-- 블루프린트 함수 후킹은 쓰지 않는다. UE4SS 의 HookProcessLocalScriptFunction 은 코옵 모드와 충돌해 꺼 두어야 하고,
-- 그러면 블루프린트 함수에 건 RegisterHook 은 불리지 않는다. 그래서 값의 변화를 주기적으로 읽고, 네이티브 함수 하나만 후킹한다.

local VERSION = "1.0.0"
local PREFIX = "QDS_"
local COIN = "Items/Treasure/Coins/Coin"
local TELEPORT_FRAGMENT = "Items/Consumables/TeleporterCrystal/TeleporterFragment"
-- 상자는 열쇠 개수를 인벤토리에 직접 0으로 적어서 코옵 모드의 "열쇠 함께 소모"에 걸리지 않는다
local CHEST_KEYS = {
    ["Items/KeyItems/Knights_Key/KnightsKey_Item"] = true,
    ["Items/KeyItems/Knights_Key/BrassKey_Item"] = true,
    ["Items/KeyItems/MerchantKeys/Merchant_Chest_Key_Item"] = true,
    ["Items/KeyItems/RaidersKey/RaidersKey_Item"] = true,
}

local TICK_MS = 100
local INVENTORY_SEC = 0.2
local WEAPON_SEC = 0.5
local SCAN_SEC = 1.0
local PUBLISH_SEC = 1.5          -- 아이템, 열쇠, 캐릭터 경험치
local PUBLISH_WEAPON_SEC = 4.0   -- 때릴 때마다 바뀌는 무기 경험치는 모아서 보낸다
local HELLO_IDLE_SEC = 5         -- 상대를 찾는 동안
local HELLO_SEC = 15
local PEER_TIMEOUT_SEC = 50
local ABSORB_SEC = 10
local XP_SETTLE_SEC = 6          -- 같은 처치의 경험치가 양쪽에서 집계될 때까지 기다린다
local XP_NEGATIVE_RESET_SEC = 40
local BIG_XP = 1000              -- 적 처치와 따로 들어오는 큰 경험치는 보스전 보상이다
local BIG_XP_SETTLE_SEC = 30
local TRADE_SEC = 12
local REFUND_SEC = 120
local MAX_TOTAL = 0xFFFFFF       -- 값 하나 = 구분 번호 7비트 + 누적량 24비트

local function log(fmt, ...) print(string.format("[QDCoopShare] " .. fmt .. "\n", ...)) end

---------------------------------------------------------------------------------------------------- 게임 접근

local game = {}
local cache = { items = {} }

local function valid(o) return o ~= nil and o:IsValid() end

local function assetPath(o)   -- "FS_ItemData_C /Game/A/B.B" -> "A/B"
    return o:GetFullName():match("^%S+ /Game/(.+)%.[^%.]+$")
end

-- 아이템 데이터는 게임이 항상 메모리에 올려 두므로 주소로 기억해도 된다
local function itemInfo(o)
    local address = o:GetAddress()
    local info = cache.items[address]
    if not info then
        local path = assetPath(o)
        if not path then return nil end
        info = { path = path, consumable = false, unique = false }
        pcall(function() info.consumable = o.Consumable == true end)
        pcall(function() info.unique = o.Unstackable == true end)
        cache.items[address] = info
    end
    return info
end

local function findItem(path)
    local name = path:match("([^/]+)$")
    local o = StaticFindObject("/Game/" .. path .. "." .. name)
    if valid(o) then return o end
    return nil
end

-- 객체 검색은 느리므로 못 찾았을 때는 1초에 한 번만 다시 찾는다
local function cachedFirst(class)
    if valid(cache[class]) then return cache[class] end
    local t = os.clock()
    if t < (cache[class .. "At"] or 0) then return nil end
    cache[class .. "At"] = t + 1.0
    cache[class] = FindFirstOf(class)
    return cache[class]
end

-- 플레이 중일 때만 { gi, save, player } 를 돌려준다
function game.context()
    local gi = cachedFirst("FS_GameInstance_C")
    if not valid(gi) or gi.bLoadingMap then return nil end
    local save = gi.BaseActiveSave
    if not valid(save) or save:GetClass():GetFName():ToString() ~= "FS_SaveSlot_C" then return nil end
    local player = cachedFirst("FS_PlayerChar_C")
    if not valid(player) then return nil end
    return { gi = gi, save = save, player = player }
end

function game.lifeKey(ctx) return ctx.save:GetAddress() .. "/" .. ctx.player:GetAddress() end

function game.inventory(ctx)
    local counts, infos = {}, {}
    ctx.save.InventoryContents:ForEach(function(k, v)
        local o = k:get()
        if valid(o) then
            local info = itemInfo(o)
            if info then
                counts[info.path] = v:get()
                infos[info.path] = info
            end
        end
    end)
    return counts, infos
end

function game.weaponXp(ctx)
    local r = {}
    ctx.save.WeaponXP:ForEach(function(k, v)
        local o = k:get()
        if valid(o) then
            local info = itemInfo(o)
            if info then r[info.path] = v:get() end
        end
    end)
    return r
end

function game.xp(ctx) return ctx.save.XPAmount end
function game.usedCount(ctx) return ctx.save.ConsumablesUsedCount end

function game.xpMultiplier(ctx)
    local out = {}
    ctx.player:GetXPMultiplier(out)
    local m = out.Mult
    if type(m) ~= "number" or m < 0.01 then return 1 end
    return m
end

function game.shopOpen(ctx)
    local menu = ctx.player.CurrentShopMenu
    return valid(menu) and menu:IsInViewport() == true
end

function game.readNames(ctx)
    local r = {}
    ctx.save.NamedSaveData:ForEach(function(k, v)
        local name = k:get():ToString()
        if name:sub(1, #PREFIX) == PREFIX then r[name] = v:get() end
    end)
    return r
end

function game.writeName(ctx, name, value) ctx.save.NamedSaveData:Add(FName(name), value) end

function game.giveXp(ctx, amount) ctx.player:AddXP(amount, false) end

function game.giveWeaponXp(ctx, path, amount)
    local item = findItem(path)
    if item then ctx.player:GrantXPDirectlyToWeapon(amount, item) end
end

-- 게임의 AddItemToInventory 와 같은 순서: 개수, 태그, 알림
function game.giveItem(ctx, path, count, have)
    local item = findItem(path)
    if not item then return false end
    ctx.save.InventoryContents:Add(item, have + count)
    ctx.save:AddItemTags(item, count)
    ctx.gi:GI_NotifyInventoryChanged(item, true, have == 0)
    pcall(function()
        local notice = cachedFirst("ItemGetNotification_C")
        if valid(notice) then notice:PickedupItem(item, item, count) end
    end)
    return true
end

-- 상자가 열쇠를 없앨 때와 같은 순서
function game.takeAll(ctx, path)
    local item = findItem(path)
    if not item then return false end
    ctx.save.InventoryContents:Add(item, 0)
    ctx.save:FullyRefreshInventoryTagCount()
    ctx.gi:GI_NotifyInventoryChanged(item, false, false)
    return true
end

---------------------------------------------------------------------------------------------------- 상태

-- 컴퓨터마다 다른 짧은 식별자. 이름 자체는 보내지 않고 해시만 쓴다.
local function hashId(text)
    local h = 2166136261
    for i = 1, #text do h = ((h ~ text:byte(i)) * 16777619) & 0xFFFFFFFF end
    return string.format("%06x", h & 0xFFFFFF)
end

local S = {
    id = hashId((os.getenv("COMPUTERNAME") or "") .. "/" .. (os.getenv("USERNAME") or "") .. "/" .. (os.getenv("USERPROFILE") or "")),
    tag = nil,            -- 이번 실행의 구분 번호(1..127)
    hello = 0,            -- 마지막으로 적은 시각
    helloAt = -1e9,
    totals = {},          -- 이름표 -> 누적량 (이번 실행에서 내가 얻은 것)
    written = {},         -- 세이브에 적어 둔 값
    dirtyAt = nil, dirtyWeaponAt = nil,
    peers = {},           -- 식별자 -> { hello, live, seenAt, seen = { 이름표 -> { 구분 번호 -> 누적량 } }, big = {} }
    life = nil, absorbUntil = 0,
    xp = nil, inventory = nil, weapons = nil, used = nil,
    shopUntil = 0,
    sawKill = false,      -- 적의 죽음을 실제로 감지한 적이 있다. 없으면 경험치를 두 번 줄 수 있으므로 나누지 않는다.
    decreases = {},       -- 최근에 줄어든 아이템: { path, count, at }
    owed = 0, owedSince = nil, owedMin = 0, negativeSince = nil,
    big = {}, bigSince = {},
    pendingWeapon = {},
    nextInventory = 0, nextWeapon = 0, nextScan = 0,
}

local function now() return os.clock() end

local function active(t)
    for _, p in pairs(S.peers) do
        if p.live and t - p.seenAt < PEER_TIMEOUT_SEC then return true end
    end
    return false
end

local function addLocal(key, amount, t)
    if amount <= 0 or not active(t) then return end
    S.totals[key] = math.min((S.totals[key] or 0) + amount, MAX_TOTAL)
    if key:sub(1, 2) == "w:" then S.dirtyWeaponAt = S.dirtyWeaponAt or t else S.dirtyAt = S.dirtyAt or t end
end

---------------------------------------------------------------------------------------------------- 내 쪽 변화 읽기

-- 배수가 붙은 실제 증가량을 원래 경험치로 되돌린다 (게임은 원래 값 x 배수를 내림한다)
local function baseXp(delta, multiplier) return math.ceil(delta / multiplier - 1e-4) end

local function takeXpDelta(ctx)
    local xp = game.xp(ctx)
    local delta = S.xp and xp - S.xp or 0
    S.xp = xp
    if delta <= 0 then return 0 end
    return baseXp(delta, game.xpMultiplier(ctx))
end

-- 적이 죽는 순간. 코옵 모드는 상대가 움직이는 적의 AI 를 꺼 두므로, 꺼져 있으면 상대 쪽에서 난 처치가 여기서 재현된 것이다.
-- 그 경험치는 상대도 받았으므로 상대가 보내 올 몫에서 뺀다.
local function onEnemyDying(enemy)
    local ctx = game.context()
    if not ctx or game.lifeKey(ctx) ~= S.life then return end
    local amount = takeXpDelta(ctx)
    if amount <= 0 then return end
    S.sawKill = true
    if enemy.bIsAIDisabled then S.owed = S.owed - amount else addLocal("x", amount, now()) end
end

local function pollXp(ctx, t)
    local amount = takeXpDelta(ctx)
    if amount <= 0 then return end
    if amount >= BIG_XP then
        -- 보스전 보상은 양쪽 게임이 각자 준다. 횟수를 서로 비교해 한쪽만 받았을 때 채운다.
        S.big[amount] = (S.big[amount] or 0) + 1
        addLocal("b:" .. amount, 1, t)
    elseif S.sawKill then
        addLocal("x", amount, t)
    end
end

local function recentDecrease(path, t, within)
    local n = 0
    for _, d in ipairs(S.decreases) do
        if d.path == path and t - d.at <= within then n = n + d.count end
    end
    return n
end

local function consumeDecrease(path, count, t, within)
    for _, d in ipairs(S.decreases) do
        if count <= 0 then return end
        if d.path == path and t - d.at <= within then
            local n = math.min(d.count, count)
            d.count = d.count - n
            count = count - n
        end
    end
end

local function pollInventory(ctx, t)
    if game.shopOpen(ctx) then S.shopUntil = t + 1.0 end
    local shop = t < S.shopUntil
    local counts, infos = game.inventory(ctx)
    local used = game.usedCount(ctx)
    local usedNow = math.max(0, used - (S.used or used))
    S.used = used
    local old = S.inventory
    S.inventory = counts
    if not old then return end

    local gained, kinds = {}, 0
    for path, n in pairs(counts) do
        local d = n - (old[path] or 0)
        if d > 0 then
            gained[path] = d
            kinds = kinds + 1
        elseif d < 0 then
            if n == 0 and CHEST_KEYS[path] then addLocal("k:" .. path, 1, t) end
            local info = infos[path]
            if not shop and (info.consumable or path == COIN) then
                -- 써서 줄어든 것과 상대에게 건네준 것을 나눈다. 쓰면 게임의 사용 횟수가 함께 오른다.
                local spent = math.min(usedNow, -d)
                usedNow = usedNow - spent
                local handed = -d - spent
                if path == TELEPORT_FRAGMENT then handed = -d end
                if handed > 0 then S.decreases[#S.decreases + 1] = { path = path, count = handed, at = t } end
            end
        end
    end
    for i = #S.decreases, 1, -1 do
        if S.decreases[i].count <= 0 or t - S.decreases[i].at > REFUND_SEC then table.remove(S.decreases, i) end
    end
    if shop or t < S.absorbUntil or kinds > 8 then return end   -- 한꺼번에 많이 바뀌면 줍기가 아니라 불러오기다

    for path, d in pairs(gained) do
        local info = infos[path]
        if info.consumable or path == COIN then
            if path == TELEPORT_FRAGMENT then   -- 이동을 취소하면 게임이 돌려준다. 새로 얻은 것이 아니다.
                local back = math.min(d, recentDecrease(path, t, REFUND_SEC))
                consumeDecrease(path, back, t, REFUND_SEC)
                d = d - back
            end
            addLocal("i:" .. path, info.unique and math.min(d, 1) or d, t)
        end
    end
end

local function pollWeapons(ctx, t)
    local cur = game.weaponXp(ctx)
    local old = S.weapons
    S.weapons = cur
    if not old or t < S.absorbUntil then return end
    for path, xp in pairs(cur) do
        local d = xp - (old[path] or 0)
        if d > 0.001 then addLocal("w:" .. path, d * 10, t) end
    end
end

---------------------------------------------------------------------------------------------------- 상대에게서 온 것 적용

local function giveItemShare(ctx, path, count, t)
    if path ~= TELEPORT_FRAGMENT then
        -- 방금 내가 건네준 아이템이 상대에게 들어간 것이면 교환이다. 되돌려 받지 않는다.
        local traded = math.min(count, recentDecrease(path, t, TRADE_SEC))
        if traded > 0 then
            consumeDecrease(path, traded, t, TRADE_SEC)
            count = count - traded
        end
    end
    if count <= 0 then return end
    local counts, infos = game.inventory(ctx)
    local have = counts[path] or 0
    if infos[path] and infos[path].unique then
        if have > 0 then return end
        count = 1
    end
    if game.giveItem(ctx, path, count, have) then
        if S.inventory then S.inventory[path] = (S.inventory[path] or 0) + count end
        log("item +%d %s", count, path)
    else
        log("item not found: %s", path)
    end
end

local function giveWeaponShare(ctx, path, amount)
    amount = amount + (S.pendingWeapon[path] or 0)
    S.pendingWeapon[path] = nil
    local counts = game.inventory(ctx)
    if (counts[path] or 0) <= 0 then   -- 아직 없는 무기: 생기면 준다
        S.pendingWeapon[path] = amount
        return
    end
    local before = game.weaponXp(ctx)[path] or 0
    game.giveWeaponXp(ctx, path, amount)
    local got = (game.weaponXp(ctx)[path] or 0) - before
    if S.weapons then S.weapons[path] = (S.weapons[path] or 0) + got end
    log("weapon xp +%.1f %s", got, path)
end

local function receive(ctx, peer, key, amount, t)
    local kind, rest = key:sub(1, 2), key:sub(3)
    if key == "x" then
        S.owed = S.owed + amount
    elseif kind == "b:" then
        local xp = tonumber(rest)
        if xp then peer.big[xp] = (peer.big[xp] or 0) + amount end
    elseif kind == "w:" then
        giveWeaponShare(ctx, rest, amount / 10)
    elseif kind == "i:" then
        giveItemShare(ctx, rest, amount, t)
    elseif kind == "k:" then
        local counts = game.inventory(ctx)
        if CHEST_KEYS[rest] and (counts[rest] or 0) > 0 and game.takeAll(ctx, rest) then
            if S.inventory then S.inventory[rest] = 0 end
            log("key used by a teammate: %s", rest)
        end
    end
end

local function giveXpShare(ctx, amount)
    local before = game.xp(ctx)
    game.giveXp(ctx, amount)
    local got = game.xp(ctx) - before
    S.xp = (S.xp or before) + got
    log("xp +%d", got)
end

-- 상대가 받은 경험치 가운데 여기서 재현되지 않은 몫만 남을 때까지 잠시 지켜본 뒤 준다
local function settleXp(ctx, t)
    if not S.sawKill then return end
    if S.owed > 0 then
        S.negativeSince = nil
        if not S.owedSince then
            S.owedSince, S.owedMin = t, S.owed
        else
            S.owedMin = math.min(S.owedMin, S.owed)
        end
        if t - S.owedSince >= XP_SETTLE_SEC then
            local amount = S.owedMin
            S.owed = S.owed - amount
            S.owedSince = nil
            giveXpShare(ctx, amount)
        end
    else
        S.owedSince = nil
        if S.owed < 0 then
            S.negativeSince = S.negativeSince or t
            if t - S.negativeSince > XP_NEGATIVE_RESET_SEC then S.owed, S.negativeSince = 0, nil end
        else
            S.negativeSince = nil
        end
    end

    local most = {}
    for _, p in pairs(S.peers) do
        for xp, n in pairs(p.big) do most[xp] = math.max(most[xp] or 0, n) end
    end
    for xp, n in pairs(most) do
        if n > (S.big[xp] or 0) then
            S.bigSince[xp] = S.bigSince[xp] or t
            if t - S.bigSince[xp] >= BIG_XP_SETTLE_SEC then
                S.bigSince[xp] = nil
                S.big[xp] = (S.big[xp] or 0) + 1
                giveXpShare(ctx, xp)
            end
        else
            S.bigSince[xp] = nil
        end
    end
end

---------------------------------------------------------------------------------------------------- 주고받기

local function pack(total) return (S.tag << 24) | math.floor(total) end
local function unpackValue(v) return v >> 24, v & 0xFFFFFF end

local function readPeers(ctx, names, t)
    local byPeer = {}
    for name, value in pairs(names) do
        local id, key = name:match("^" .. PREFIX .. "(%x%x%x%x%x%x)_(.+)$")
        if id and id ~= S.id and value >= 0 then
            byPeer[id] = byPeer[id] or {}
            byPeer[id][key] = value
        end
    end
    for id, entries in pairs(byPeer) do
        local hello = entries.t
        local p = S.peers[id]
        if hello then
            local absorb = t < S.absorbUntil   -- 처음 보는 번호의 기록은 주지 않고 기준으로만 삼는다
            local joining = false              -- 이제 막 만났다: 그 전에 쌓인 것은 모두 기준으로만 삼는다
            if not p then
                -- 세이브에 남아 있던 지난 기록일 수 있다. 시각이 바뀌는 것을 봐야 지금 함께 있는 것이다.
                p = { hello = hello, live = false, seenAt = t, seen = {}, big = {} }
                S.peers[id] = p
                joining = true
            elseif hello > p.hello then
                p.hello, p.seenAt = hello, t
                if not p.live then
                    p.live = true
                    joining = true
                    log("teammate %s connected", id)
                end
            elseif hello < p.hello then
                -- 게임 오버 등으로 세계가 이전 세이브로 돌아갔다. 상대가 다시 적을 때까지 기다린다.
                S.absorbUntil = math.max(S.absorbUntil, t + ABSORB_SEC)
                absorb = nil
            end
            if absorb ~= nil then
                for key, value in pairs(entries) do
                    if key ~= "t" then
                        local tag, total = unpackValue(value)
                        local seen = p.seen[key] or {}
                        p.seen[key] = seen
                        local last = seen[tag]
                        if joining or not p.live or (absorb and not last) then
                            seen[tag] = math.max(total, last or 0)
                        elseif total > (last or 0) then
                            seen[tag] = total
                            local ok, err = pcall(receive, ctx, p, key, total - (last or 0), t)
                            if not ok then log("could not apply %s: %s", key, tostring(err)) end
                        end
                    end
                end
            end
        end
    end
end

local function name(key) return PREFIX .. S.id .. "_" .. key end

local function publish(ctx, names, t)
    if not S.tag then
        -- 세이브에 남은 내 지난 기록과 겹치지 않는 번호를 고른다
        local taken = {}
        for n, v in pairs(names) do
            if n:sub(1, #name("")) == name("") and n ~= name("t") then taken[(v >> 24)] = true end
        end
        S.tag = os.time() % 127 + 1
        while taken[S.tag] do S.tag = S.tag % 127 + 1 end
    end

    local due = (S.dirtyAt and t - S.dirtyAt >= PUBLISH_SEC) or (S.dirtyWeaponAt and t - S.dirtyWeaponAt >= PUBLISH_WEAPON_SEC)
    local isActive = active(t)
    if t - S.helloAt >= (isActive and HELLO_SEC or HELLO_IDLE_SEC) then due = true end
    -- 세계가 되돌려졌거나 호스트의 값으로 덮였으면 내 기록을 다시 적는다
    for key, value in pairs(S.written) do
        if names[name(key)] ~= value then due = true end
    end
    if not due then return end

    for key, total in pairs(S.totals) do
        local value = pack(total)
        if names[name(key)] ~= value then game.writeName(ctx, name(key), value) end
        S.written[key] = value
    end
    S.hello = math.max(os.time(), S.hello + 1, (names[name("t")] or 0) + 1)
    game.writeName(ctx, name("t"), S.hello)
    S.written.t = S.hello
    S.helloAt, S.dirtyAt, S.dirtyWeaponAt = t, nil, nil
end

---------------------------------------------------------------------------------------------------- 실행

-- 불러오기, 사망 후 재시작, 체크포인트 휴식: 값이 통째로 바뀌므로 그 차이를 얻은 것으로 치지 않는다
local function newLife(ctx, life, t)
    S.life = life
    S.absorbUntil = math.max(S.absorbUntil, t + 3)
    S.xp = game.xp(ctx)
    S.inventory, S.weapons, S.used = nil, nil, nil
    S.decreases = {}
end

local function tick()
    local ctx = game.context()
    if not ctx then
        S.life = nil
        return
    end
    local t = now()
    local life = game.lifeKey(ctx)
    if life ~= S.life then newLife(ctx, life, t) end

    pollXp(ctx, t)
    if t >= S.nextInventory then
        S.nextInventory = t + INVENTORY_SEC
        pollInventory(ctx, t)
    end
    if t >= S.nextWeapon then
        S.nextWeapon = t + WEAPON_SEC
        pollWeapons(ctx, t)
    end
    if t >= S.nextScan then
        S.nextScan = t + SCAN_SEC
        local names = game.readNames(ctx)
        readPeers(ctx, names, t)
        publish(ctx, names, t)
        for path in pairs(S.pendingWeapon) do giveWeaponShare(ctx, path, 0) end
        settleXp(ctx, t)
    end
end

local lastError, errorCount = nil, 0
local function guarded(f, ...)
    local ok, err = pcall(f, ...)
    if ok then return end
    err = tostring(err)
    if err ~= lastError then
        lastError, errorCount = err, errorCount + 1
        if errorCount <= 20 then log("error: %s", err) end
    end
end

-- EnemyBase.Kill 이 경험치를 준 직후 자기 자신에게 부르는 네이티브 함수
RegisterHook("/Script/Engine.Actor:SetActorEnableCollision", function(context)
    guarded(function()
        local o = context:get()
        if valid(o) and o:IsA("/Game/Enemies/EnemyBase.EnemyBase_C") then onEnemyDying(o) end
    end)
end, function() end)

LoopInGameThreadWithDelay(TICK_MS, function() guarded(tick) end)
log("%s loaded, id %s", VERSION, S.id)
