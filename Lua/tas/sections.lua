-- Splits a run into checkpoint-anchored sections so you can iterate on one of them
-- without simulating everything before it. Sections before `from` are skipped
-- entirely; the first one that runs starts at its checkpoint first, through the
-- game's real reset (tas.start_at_checkpoint), so it plays the same as a full run
-- that reached that checkpoint and reset there.
--
-- Section times are remembered between runs in "<script>.sections.txt" next to the
-- script, and each section prints how it compares with the last and best runs. In
-- game they also go to the splits panel (top right; console `splits` or F2 F11
-- toggles it), so the log doesn't have to stay open.
local Frame = require("tas.frame")

local Sections = {}

-- ---------------------------------------------------------------- saved times

local function times_path()
    if not (__tas_read and __tas_write and __tas_script_name) then return nil end
    return __tas_script_name .. ".sections.txt"
end

-- name -> { last = n, best = n }, plus the order names were first seen in so the
-- file stays in run order.
local function load_times(path)
    local times, order = {}, {}
    if not path then return times, order end
    local text = __tas_read(path)
    if not text then return times, order end
    for line in text:gmatch("[^\r\n]+") do
        local name, last, best = line:match("^(.-)\t(%d+)\t(%d+)$")
        if name then
            times[name] = { last = tonumber(last), best = tonumber(best) }
            order[#order + 1] = name
        end
    end
    return times, order
end

local function save_times(path, times, order)
    if not path then return end
    local out = {}
    for _, name in ipairs(order) do
        local t = times[name]
        out[#out + 1] = string.format("%s\t%d\t%d", name, t.last, t.best)
    end
    __tas_write(path, table.concat(out, "\n") .. "\n")
end

-- "+3" / "-2" frames, "same", or "new" when there's nothing saved to compare with.
local function delta(took, ref)
    if not ref then return "new" end
    local d = took - ref
    if d == 0 then return "same" end
    return string.format("%+d", d)
end

-- The in-game splits panel (C# SplitsController through the game bridge). Offline
-- there is no bridge and this does nothing.
local function splits(method, ...)
    local game = __tas_game
    if game then game[method](...) end
end

-- ---------------------------------------------------------------- sections

function Sections.new(tas, from)
    from = from or 0
    local n = -1
    local self = {}

    local path = times_path()
    local times, order = load_times(path)
    splits("splits_begin", __tas_script_name or "")

    -- `checkpoint` is the checkpoint index + 1 (0 = level start, no reset), so a
    -- section can be numbered by how many checkpoints precede it.
    function self.section(name, checkpoint, fn)
        n = n + 1
        if n < from then
            local t = times[name]
            splits("split_skipped", n, name, t and t.best or -1)
            return self
        end
        local cp = (checkpoint or 0) - 1
        if n == from and cp >= 0 then
            print(string.format("[skip] starting at section %d from checkpoint %d", n, cp))
            -- Let the restarted level run a few normal frames first. Reloading on the
            -- very first frame after the level restart (a frame with no physics step)
            -- made the new scene start one physics step behind a full run's reset:
            -- every rigidbody was missing its first gravity step, enough to change
            -- aims and grabs (sections 1, 3, 4 of examples/induction.lua).
            tas.wait(5)
            tas.start_at_checkpoint(cp)
        end

        -- Every section starts with no sticky input, whether it was reached by
        -- playing through or skipped to, so both paths feed it the same frames.
        tas.release_all()

        local start = tas.frame_count()
        print(string.format("[section %d] %s: start (frame %d)", n, name, start))
        splits("split_started", n, name, start)
        -- Optional observer (tas.statelog sets these); does nothing otherwise.
        if tas.__section_begin then tas.__section_begin(n, name, from) end
        fn()
        if tas.__section_end then tas.__section_end(n, name) end
        local took = tas.frame_count() - start

        local t = times[name]
        local gold = t and took < t.best
        print(string.format("[section %d] %s: %d frames (%.2fs) | vs last: %s | vs best: %s%s | run total: %d",
            n, name, took, took * Frame.FIXED_DT,
            delta(took, t and t.last), delta(took, t and t.best), gold and " (new best)" or "",
            tas.frame_count()))
        splits("split_done", n, name, took, t and t.last or -1, t and t.best or -1)

        if not t then
            t = { last = took, best = took }
            times[name] = t
            order[#order + 1] = name
        else
            t.last = took
            if took < t.best then t.best = took end
        end
        save_times(path, times, order)
        return self
    end

    return self
end

return Sections
