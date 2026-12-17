-- Per-frame state log for sections: finds the first frame where a section that was
-- skipped to (tas.start_at_checkpoint) stops matching the same section played
-- through from the level start.
--
--   local tas = require("tas").new()
--   local s = require("tas.sections").new(tas, from)
--   require("tas.statelog").attach(tas)
--
-- A run from the level start (from = 0) is the reference: each section it finishes
-- is saved to "<script>.state.ref.tsv" (sections it didn't finish keep their old
-- rows). A run that skips ahead compares every section it plays against those rows
-- as it goes, and prints the first frame that differs, which fields differ, and
-- whether the inputs or the game state changed first:
--   * the inputs differ while everything logged on the frame before was identical:
--     the script made a different input from the same visible state (Lua or bridge
--     state that carries between sections, such as aim_lead, or something not logged)
--   * the state differs with identical inputs: the game simulated the same input
--     differently (state hidden in the game or the physics engine)
--   * frame 0 differs: the section starts from a different state (the reset itself)
--
-- Every run also writes all of its rows to "<script>.state.last.tsv" to diff by hand.
-- Rows are numbered per section: frame 0 is the state when the section begins (before
-- its first input), frame j the state after its j-th frame, plus that frame's input.
-- Numbers are written with 9 significant digits, enough to tell any two floats apart,
-- so equal text means bit-identical values.
--
-- The first `opts.bodies` frames of each section (default 10) also log every active
-- rigidbody (position, rotation, velocities, asleep, kinematic) to
-- "<script>.bodies.ref.tsv" / ".bodies.last.tsv", and a skip run prints the first of
-- those frames where any body differs from the reference, and which bodies. Objects
-- the script only looks at aren't in the main rows until it takes a handle on them,
-- so this is what shows a section starting with an object somewhere else.
-- Needs game.bodies() (plugin built with it); without it this part is skipped.
--
-- Logging only reads game state: the run plays the same with or without it.

local StateLog = {}

-- Inputs of the frame (empty on frame 0), then the state after it.
local INPUTS = { "mh", "mv", "lh", "lv", "jump", "grab", "rotate" }
local STATE = {
    "px", "py", "pz", "vx", "vy", "vz", "yaw", "pitch",
    "grounded", "can_jump", "jump_cd", "mantling", "scale",
    "ready", "grabbing", "held", "hx", "hy", "hz", "hscale",
    "epoch", "targets",
}
local FIELDS = {}
for _, f in ipairs(INPUTS) do FIELDS[#FIELDS + 1] = f end
for _, f in ipairs(STATE) do FIELDS[#FIELDS + 1] = f end
local N_INPUTS = #INPUTS

local function num(v) return string.format("%.9g", v or 0) end
local function bit(v) return v and "1" or "0" end

local function split(s)
    local t, i = {}, 1
    while true do
        local k = s:find("\t", i, true)
        if not k then t[#t + 1] = s:sub(i); return t end
        t[#t + 1] = s:sub(i, k - 1)
        i = k + 1
    end
end

-- One row (without the where column): inputs of frame `f` (nil = section start), then
-- the state the game is in right now. `handles` are the nearest() handles the section
-- has taken so far; their positions show objects the player isn't holding.
local function snapshot(game, f, handles)
    local cells = {}
    if f then
        cells[1] = num(f["Move Horizontal"]); cells[2] = num(f["Move Vertical"])
        cells[3] = num(f["Look Horizontal"]); cells[4] = num(f["Look Vertical"])
        cells[5] = bit(f["Jump"]); cells[6] = bit(f["Grab"]); cells[7] = bit(f["Rotate"])
    else
        for i = 1, N_INPUTS do cells[i] = "" end
    end

    local px, py, pz = game.player_pos()
    local vx, vy, vz = game.velocity()
    local yaw, pitch = game.facing()
    local grabbing = game.is_grabbing()
    local held, hx, hy, hz, hs = "", 0, 0, 0, 0
    if grabbing then
        held = game.grabbed_name()
        hx, hy, hz = game.held_pos()
        hs = game.held_scale()
    end
    local targets = {}
    for i, h in ipairs(handles) do
        local ok, tx, ty, tz = pcall(game.target_pos, h)
        targets[i] = ok and (num(tx) .. "," .. num(ty) .. "," .. num(tz)) or "gone"
    end

    local s = {
        num(px), num(py), num(pz), num(vx), num(vy), num(vz), num(yaw), num(pitch),
        bit(game.grounded()), bit(game.can_jump()), num(game.jump_cooldown()),
        bit(game.is_mantling()), num(game.player_scale()),
        bit(game.is_ready_to_grab()), bit(grabbing), held, num(hx), num(hy), num(hz), num(hs),
        tostring(game.checkpoint_epoch()), table.concat(targets, ";"),
    }
    for _, c in ipairs(s) do cells[#cells + 1] = c end
    return table.concat(cells, "\t")
end

-- name -> { [j] = row }, plus section names in file order.
local function load_rows(path)
    local rows, order = {}, {}
    local text = __tas_read(path)
    if not text then return rows, order end
    local first = true
    for line in text:gmatch("[^\r\n]+") do
        if first then
            first = false   -- header
        else
            local name, j, rest = line:match("^(.-)\t(%d+)\t(.*)$")
            if name then
                -- drop the trailing where column
                local body = rest:match("^(.*)\t[^\t]*$") or rest
                if not rows[name] then rows[name] = {}; order[#order + 1] = name end
                rows[name][tonumber(j)] = body
            end
        end
    end
    return rows, order
end

local function write_rows(path, rows, wheres, order)
    local out = { "section\tframe\t" .. table.concat(FIELDS, "\t") .. "\twhere" }
    for _, name in ipairs(order) do
        local r, w = rows[name], wheres and wheres[name] or {}
        local j = 0
        while r[j] do
            out[#out + 1] = name .. "\t" .. j .. "\t" .. r[j] .. "\t" .. (w[j] or "")
            j = j + 1
        end
    end
    __tas_write(path, table.concat(out, "\n") .. "\n")
end

-- Explain how row `got` differs from `want` (same section frame j).
local function describe(j, got, want, prev_same)
    local a, b = split(got), split(want)
    local inputs, state = {}, {}
    for i = 1, #FIELDS do
        if a[i] ~= b[i] then
            local x, y = tonumber(a[i]), tonumber(b[i])
            local d = ""
            if x and y then d = string.format(" (%+.3g)", x - y) end
            local s = string.format("%s: %s vs %s%s", FIELDS[i], a[i] or "?", b[i] or "?", d)
            if i <= N_INPUTS then inputs[#inputs + 1] = s else state[#state + 1] = s end
        end
    end
    local lines = {}
    if #inputs > 0 then lines[#lines + 1] = "  input  " .. table.concat(inputs, " | ") end
    if #state > 0 then lines[#lines + 1] = "  state  " .. table.concat(state, " | ") end
    if j == 0 then
        lines[#lines + 1] = "  -> the section STARTS from a different state: the reset doesn't land the same"
    elseif #inputs > 0 and a[#FIELDS] ~= b[#FIELDS] then
        lines[#lines + 1] = "  -> an object the script aims at (targets) is somewhere else, so the script " ..
            "steered differently: the objects didn't start or move the same (see the [bodies] lines)"
    elseif #inputs > 0 and prev_same then
        lines[#lines + 1] = "  -> different INPUT from identical logged state: the script/bridge carried " ..
            "something between sections (aim_lead, a handle...) or read state that isn't logged"
    elseif #inputs == 0 then
        lines[#lines + 1] = "  -> same input, different result: hidden game/physics state differs"
    end
    return table.concat(lines, "\n")
end

-- ---------------------------------------------------------------- rigidbodies

local BODY_FIELDS = { "pos", "rot", "vel", "angvel", "asleep", "kinematic" }
-- The "~load" pseudo-body: timing since the last scene load (game.load_timing).
-- (Time.fixedTime counts from game launch, so it's never compared.)
local LOAD_FIELDS = { "physics_steps", "frames", "timeSinceLevelLoad", "gravity_y" }

local function load_line(game)
    local ok, steps, frames, tsl, fixed, g = pcall(function() return game.load_timing() end)
    if not ok or steps == nil then return nil end
    return string.format("~load\t%d\t%d\t%.9g\t%.9g", steps, frames, tsl, g)
end

-- game.bodies() text -> { path = "rest of line" }, or nil without the query.
local function body_snapshot(game)
    local ok, text = pcall(function() return game.bodies() end)
    if not ok or type(text) ~= "string" then return nil end
    return text
end

local function body_map(text)
    local m = {}
    for line in text:gmatch("[^\n]+") do
        local path, rest = line:match("^([^\t]*)\t(.*)$")
        if path then m[path] = rest end
    end
    return m
end

local function load_bodies(path)
    local out = {}
    local text = __tas_read(path)
    if not text then return out end
    for line in text:gmatch("[^\r\n]+") do
        local name, j, body = line:match("^(.-)\t(%d+)\t(.*)$")
        if name then
            out[name] = out[name] or {}
            j = tonumber(j)
            out[name][j] = out[name][j] and (out[name][j] .. "\n" .. body) or body
        end
    end
    return out
end

local function write_bodies(path, bodies, order)
    local out = {}
    for _, name in ipairs(order) do
        local b = bodies[name]
        if b then
            local j = 0
            while b[j] do
                for line in b[j]:gmatch("[^\n]+") do out[#out + 1] = name .. "\t" .. j .. "\t" .. line end
                j = j + 1
            end
        end
    end
    __tas_write(path, table.concat(out, "\n") .. "\n")
end

-- Lines describing how body snapshot `got` differs from `want`, or nil if identical.
local function describe_bodies(got, want, max)
    if got == want then return nil end
    local a, b = body_map(got), body_map(want)
    local paths, lines = {}, {}
    for p in pairs(a) do paths[#paths + 1] = p end
    for p in pairs(b) do if not a[p] then paths[#paths + 1] = p end end
    table.sort(paths)
    local n = 0
    for _, p in ipairs(paths) do
        local x, y = a[p], b[p]
        if x ~= y then
            n = n + 1
            if n <= max then
                if not y then lines[#lines + 1] = "    " .. p .. ": only in this run"
                elseif not x then lines[#lines + 1] = "    " .. p .. ": only in the reference"
                else
                    local fx, fy, d = split(x), split(y), {}
                    for i, f in ipairs(p == "~load" and LOAD_FIELDS or BODY_FIELDS) do
                        if fx[i] ~= fy[i] then d[#d + 1] = f .. " " .. tostring(fx[i]) .. " vs " .. tostring(fy[i]) end
                    end
                    lines[#lines + 1] = "    " .. p .. ": " .. table.concat(d, " | ")
                end
            end
        end
    end
    if n == 0 then return nil end
    if n > max then lines[#lines + 1] = string.format("    ... and %d more", n - max) end
    return string.format("%d of %d bodies differ:\n%s", n, #paths, table.concat(lines, "\n"))
end

-- opts.compare_full = true also compares runs from the level start against the
-- previous reference (are two full runs identical?) before replacing it.
function StateLog.attach(tas, opts)
    opts = opts or {}
    local game = __tas_game
    if not (game and __tas_read and __tas_write and __tas_script_name) then return tas end

    local ref_path = __tas_script_name .. ".state.ref.tsv"
    local last_path = __tas_script_name .. ".state.last.tsv"
    local ref, ref_order = load_rows(ref_path)
    local body_frames = opts.bodies or 10
    local bref_path = __tas_script_name .. ".bodies.ref.tsv"
    local blast_path = __tas_script_name .. ".bodies.last.tsv"
    local bref = load_bodies(bref_path)
    local bodies = {}             -- section name -> { [j] = snapshot text }

    local run_from = nil          -- sections' `from` for this run
    local rows, wheres, order = {}, {}, {}
    local finished = {}           -- sections this run completed
    local cur = nil               -- { name, j, handles, diverged, prev_same }

    local function compare(row)
        if not cur or cur.diverged or cur.skip_compare then return end
        local want = ref[cur.name] and ref[cur.name][cur.j]
        if want == nil then
            if not cur.ref_ended then
                cur.ref_ended = true
                print(string.format("[statelog] %s: the reference ends at section frame %d (still running)",
                    cur.name, cur.j - 1))
            end
            return
        end
        if row == want then cur.prev_same = true; return end
        cur.diverged = cur.j
        local where = __tas_where and __tas_where() or "?"
        print(string.format("[statelog] %s: first difference from the reference at section frame %d " ..
            "(run frame %d, %s)\n%s",
            cur.name, cur.j, tas.frame_count(), where, describe(cur.j, row, want, cur.prev_same)))
    end

    local function record_bodies()
        if cur.j >= body_frames or cur.no_bodies then return end
        local snap = body_snapshot(game)
        if not snap then cur.no_bodies = true; return end
        local timing = load_line(game)
        if timing then
            snap = timing .. "\n" .. snap
            if cur.j == 0 then print("[statelog] " .. cur.name .. ": section begins at " .. timing:gsub("\t", " ")) end
        end
        bodies[cur.name][cur.j] = snap
        if cur.skip_compare or cur.bodies_diverged then return end
        local want = bref[cur.name] and bref[cur.name][cur.j]
        if want == nil then return end
        local d = describe_bodies(snap, want, 12)
        if d then
            cur.bodies_diverged = true
            print(string.format("[statelog] [bodies] %s: section frame %d, %s", cur.name, cur.j, d))
        elseif cur.j == body_frames - 1 then
            print(string.format("[statelog] [bodies] %s: every rigidbody identical for the first %d frames",
                cur.name, body_frames))
        end
    end

    local function record(row)
        if not cur then return end
        record_bodies()
        rows[cur.name][cur.j] = row
        wheres[cur.name][cur.j] = __tas_where and __tas_where() or ""
        compare(row)
        cur.j = cur.j + 1
    end

    -- Log after every frame the live sink hands over. A push of n frames yields n
    -- times, so wrap it one frame at a time; the frame table isn't changed meanwhile.
    local live = tas.sink.inner or tas.sink
    local push = live.push
    live.push = function(self, frame, n)
        for _ = 1, n do
            push(self, frame, 1)
            if cur then record(snapshot(game, frame, cur.handles)) end
        end
    end

    -- Remember the handles each section takes, to log where those objects are.
    local nearest = tas.nearest
    tas.nearest = function(...)
        local h = nearest(...)
        if h and cur then cur.handles[#cur.handles + 1] = h end
        return h
    end

    -- Called by sections.lua around each section it runs.
    tas.__section_begin = function(n, name, from)
        if run_from == nil then run_from = from end
        cur = { name = name, j = 0, handles = {}, prev_same = false,
                skip_compare = (run_from == 0 and not opts.compare_full) }
        if not rows[name] then order[#order + 1] = name end
        rows[name], wheres[name], bodies[name] = {}, {}, {}
        record(snapshot(game, nil, cur.handles))
    end

    tas.__section_end = function(n, name)
        if cur and not cur.skip_compare and not cur.diverged and ref[name] then
            local frames = cur.j - 1
            local ref_frames = #ref[name]
            if frames == ref_frames then
                print(string.format("[statelog] %s: all %d frames identical to the reference", name, frames))
            else
                print(string.format("[statelog] %s: identical for %d frames, but the reference has %d",
                    name, math.min(frames, ref_frames), ref_frames))
            end
        end
        finished[name] = true
        cur = nil
    end

    local autosave = __tas_autosave
    __tas_autosave = function()
        if autosave then autosave() end
        if #order == 0 then return end
        write_rows(last_path, rows, wheres, order)
        write_bodies(blast_path, bodies, order)
        if run_from == 0 then
            -- Only sections played through from the level start are a reference.
            local merged, merged_order = {}, {}
            for _, name in ipairs(ref_order) do
                merged[name] = ref[name]; merged_order[#merged_order + 1] = name
            end
            for _, name in ipairs(order) do
                if finished[name] then
                    if not merged[name] then merged_order[#merged_order + 1] = name end
                    merged[name] = rows[name]
                end
            end
            write_rows(ref_path, merged, nil, merged_order)
            local bmerged = {}
            for _, name in ipairs(merged_order) do
                bmerged[name] = finished[name] and bodies[name] or bref[name]
            end
            write_bodies(bref_path, bmerged, merged_order)
            print("[statelog] saved the reference rows to " .. ref_path)
        end
        print("[statelog] saved this run's rows to " .. last_path)
    end

    return tas
end

return StateLog
