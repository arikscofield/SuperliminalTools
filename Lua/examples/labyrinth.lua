-- Written for 1.10.2020.12.10

local tas = require("tas").new()
local s = require("tas.sections").new(tas, 0) -- Change the `0` to the checkpoint that you want to start at; for faster development

tas.level("Chase_Live")
tas.record("labyrinth_dump.csv")

local speedup = 1
local stop_at = -1


local function set_speed(checkpoint)
	if stop_at == checkpoint then
		tas.speed(1)
	--else
	--	tas.speed(speedup)
	end
end

tas.speed(speedup)

-- 3909 frames
s.section("Starting hallways", 0, function()
	set_speed(0)
	
	tas.lock_move(359.6592)
	tas.look(0, 0, 100)
	
	-- adjust slightly more left
	tas.wait_until_pos("z", -156)
	tas.lock_move(355.1)
	
	-- first turn
	tas.wait_until_pos("z", -139.7)
	tas.lock_move(275.9, 1, 6)
	tas.look(270, 0, 25)
	
	-- second turn
	tas.wait_until_pos("x", -60)
	tas.lock_move(301.5, 1, 2)
	tas.wait_until_pos("x", -61.1)
	tas.lock_move(344.4, 1, 4)
	tas.look(350, -20, 25)
	
	-- first audio skip
	tas.wait_until_pos("z", -133.2)
	tas.jump(25) --  jump onto cart
	tas.wait_can_jump()
	tas.hold("Jump") -- jump onto canisters
	tas.lock_move(338)
	tas.wait(5)
	tas.wait_until_grounded()
	tas.lock_move(0, 0.905)
	tas.release("Jump")
	
	 -- jump to door ledge
	tas.wait_can_jump()
	tas.lock_move(-5, 1)
	tas.hold("Jump")
	
	-- slow down a tiny bit because of jump cooldown
	tas.wait_until_pos("z", -125)
	tas.lock_move(0, 0.75)
	tas.release("Jump")
	
	 -- jump over audio trigger
	tas.wait_can_jump()
	tas.lock_move(10)
	tas.jump_when_ready(25)
	
	------------------------------------- past first audio skip
	tas.wait_until_pos("z", -117)
	set_speed(0.1)
	
	tas.lock_move(8.8)
	
	-- turn right into vending machine hallway
	tas.wait_until_pos("z", -109.05)
	tas.lock_move(74.8, 1, 5)
	tas.lock_look_at_point(-56.86, -4.7, -108.57, 10)
	
	-- get soda
	tas.wait_until_interactable().grab()
	tas.wait(41)
	tas.lock_look_at(tas.nearest("soda"), 5).grab().unlock_look()
	tas.look(45, 0, 15)
	
	-- turn corner
	tas.wait_until_pos("x", -52.65)
	tas.lock_move(4.35, 1, 5)
	tas.wait(5).jump(25)
	tas.look(0, 0, 10)
	
	-- reize can
	tas.look(3, -8, 10)
	tas.ungrab().lock_look_at(tas.nearest("soda"))
	tas.wait(67)
	tas.grab().unlock_look()
	
	-- turn corner
	tas.wait_until_pos("z", -90.05)
	tas.lock_move(65, 1, 4)
	--tas.wait(20)
	tas.wait_until_pos("z", -89.4)
	tas.lock_move(92, 1, 2)
	tas.wait(5)
	
	tas.look(87.5, -14, 15)
	tas.wait_until_pos("x", -47.75)
	
	------------------------------- jump onto green pipes
	set_speed(0.15)
	tas.jump(12)
	tas.ungrab()
	
	-- jump onto soda can
	tas.look(268, -69.5, 10)
	tas.wait_until_pos("x", -42.2)
	tas.jump(25)
	tas.lock_move(90)
	
	-- jump onto electrical box
	tas.wait_can_jump().wait(5).hold("Jump").grab()
	tas.look(180, -69.95, 19)
	
	tas.wait_until_grounded().release("Jump")
	tas.wait_until_pos("x", -34.75)
	tas.hold("Jump")
	tas.wait_until_pos("x", -33.7)
	tas.lock_move(176.6, 1, 1)
	
	tas.spin(-1, 1, true, true)
	tas.wait(16)
	tas.ungrab().release("Jump")
	tas.jump_when_ready(25)
	
	
	-- straighten out after last doorway
	tas.wait_until_pos("z", -105.6)
	tas.lock_move(180)
	
	tas.wait_until_pos("z", -123)
	if false then -- 1901 frames
		return nil
	end
	tas.look(270.5, -14.5, 20)
	tas.lock_move(210)
	
	tas.wait(700)
	tas.lock_move(48.5)
	
	
	-------------------------------------------------- first teleport
	set_speed(0.2)
	tas.wait_until_pos("z", -100)
	tas.grab()
	
	tas.wait_until_pos("x", -41.75)
	tas.lock_move(6)
	tas.look(6, 0, 25)
	
	tas.wait_until_pos("z", -19.075)
	tas.lock_move(90)
	tas.look(90, 0, 25)
	
	tas.wait_until_pos("x", -31.5)
	tas.lock_move(110.85)
	tas.jump(10)
	
	-- prepare for second teleport
	tas.wait_until_pos("x", -24.5)
	tas.look(270, -14.2, 20)
	tas.unlock_move()
	tas.wait(100)
	tas.lock_move(48.5)
	
	-- second teleport
	tas.wait_until_pos("x", -40)
	tas.lock_look_at_point(-47.11, 1.00, -34.89)
	tas.wait(5)
	tas.grab()
	tas.unlock_look()
	
	tas.wait_until_pos("x", -41.75)
	tas.lock_move(6)
	tas.look(6, 0, 25)
	
	tas.wait_until_pos("z", -19.0)
	tas.lock_move(90)
	tas.look(90, 0, 25)
	
	-- prepare for third teleport
	tas.wait_until_pos("x", -36)
	tas.unlock_move()
	tas.look(270, -14.2, 20)
	tas.unlock_move()
	tas.wait(100)
	tas.lock_move(48.5)
	
	-- third teleport
	tas.wait_until_pos("x", -40)
	tas.lock_look_at_point(-47.11, 1.00, -34.89)
	tas.wait(5)
	tas.grab()
	tas.unlock_look()
	
	-- prepare for last teleport
	tas.wait_until_pos("x", -41.75)
	tas.unlock_move()
	tas.look(270, -14.2, 20)
	tas.wait(100)
	
	-- last teleport
	tas.wait_until_pos("x", -43)
	tas.grab()
	
	tas.wait_until_pos("x", -50)
	tas.lock_move(270)
	tas.wait_until_grounded()
	tas.wait_until_airborne()
	tas.lock_move(0)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 1797 frames
s.section("Painting room", 1, function()
	set_speed(1)
	
	tas.lock_move(10.8)
	tas.lock_look_at(tas.nearest("clock", 2), 50)
	
	-- click alarm clock - tp
	tas.wait_until_pos("z", 137.375)
	--tas.wait_until_actionable()
	tas.grab()
	tas.unlock_look().unlock_move()
	
	-- grab and place painting on ceiling
	tas.hold("Jump")
	tas.look(286.75, -2.8, 1).grab()
	tas.look(286, 89.95, 1).ungrab()
	
	tas.look(13, 85.95, 1).wait(16).grab()
	
	-- place it down in front of us
	tas.look(5, -25, 1).ungrab().release("Jump")
	
	tas.lock_move(-45)
	
	-- teleport through painting
	tas.wait_until_pos("x", 0)
	tas.lock_move(0, 1, 1)
	tas.wait_until_pos("z", -190.7)
	tas.lock_move(90)
	tas.wait(8)
	tas.lock_move_to_point(246.9, -193.6, 1, 0.0)
	tas.wait(8)
	tas.jump(25)
	
	-- teleport into repeating hallway
	tas.wait_until_pos("x", 250)
	tas.lock_move(14.5)
	tas.look(14.5, 0, 10)
	
	tas.wait_until_pos("x", 288.42)
	tas.lock_move(0)
	
	tas.wait_until_pos("z", -180.9)
	tas.lock_move(312)
	tas.look(283.5, 0, 10)
	
	tas.wait_until_pos("z", -179.7)
	tas.lock_move(282.7)
	tas.wait(5)
	tas.jump(25)
	
	tas.wait_until_pos("x", 277.1)
	tas.lock_move(194.5)
	tas.look(194.5, 0, 10)
	
	tas.wait_until_pos("x", 275.38)
	tas.lock_move(180)
	tas.wait_until_pos("z", -185.6)
	tas.lock_move(126)
	tas.look(126, 0, 10)
	tas.wait_until_pos("z", -187)
	tas.lock_move(102.5)
	tas.jump(25)
	tas.look(102.5, 0, 10)
	
	-- teleport into gravity-change room
	tas.wait_until_pos("x", 200)
	tas.lock_move(16)
	tas.wait_until_pos("z", -133.7)
	tas.lock_move(90)
	tas.look(90, 0, 15)
	
	---------------------------------- gravity change
	set_speed(1.1)
	
	tas.wait_until_pos("x", 250)
	
	tas.unlock_move()
	tas.wait(5)
	tas.look(0, -68, 5)
	tas.move_world(0, 1, 15)
	tas.wait(20)
	tas.move_world(180, 1, 15)
	
	tas.wait(18)
	tas.lock_move(0)
	tas.lock_look_at_point(284.2, 110.5, -122.5, 5)
	
	-- grab/trigger door to fall
	tas.jump_when_ready(25)
	tas.wait_can_jump()
	tas.hold("Jump")
	--tas.wait_until_grabbable()
	tas.wait(5)
	tas.grab()
	tas.release("Jump")
	
	tas.lock_move(350)
	tas.wait(25)
	tas.lock_move(0)
	tas.wait(25)
	tas.unlock_look()
	
	-- time a jump and grab floor door
	tas.wait_until_grounded()
	tas.unlock_move()
	tas.look(0, -80, 15)
	tas.lock_move(25)
	tas.wait(5)
	tas.hold("Jump")
	tas.wait_until_pos("z", -124.95)
	tas.lock_move(0, 0.2)
	tas.grab()
	tas.release("Jump")
	tas.wait(7)
	tas.lock_move_to_point(284.54, -110.28, 1, 0.0)
	
	-- drop the door somewhere
	tas.wait(25)
	tas.look(0, 60, 25)
	tas.ungrab()
	tas.look(0, 0, 25)
	
	
	-- jump into sideways room
	tas.wait_until_pos("z", -111.67)
	tas.jump(1)
	tas.wait(10)
	tas.lock_move_to_point(299.13, -104.93, 1, 0.0)
	tas.look(90, 0, 15)
	
	tas.wait_until_pos("x", 295.2)
	tas.hold("Jump")
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
	tas.release("Jump")
end)

-- 730 frames
s.section("orange room fall + green stair fall", 2, function()
	set_speed(2)
	
	tas.lock_move(51.4)
	
	-- jump over radio
	tas.wait(15)
	tas.jump(25).jump_when_ready(25)
	tas.look(0, 0, 25)
	
	-- turn onto pipe
	tas.wait_until_pos("x", 309.75)
	tas.lock_move(0, 1, 4)
	tas.wait_until_airborne().wait_until_grounded().wait_can_jump().wait(5)
	tas.hold("Jump")
	tas.wait(20)
	tas.lock_move(330, 1, 10)
	
	-- turn in orange fall room
	tas.wait_until_pos("x", 309)
	tas.lock_move(0, 1, 6)
	tas.release("Jump")
	
	-- jump into curved stairs fall room
	tas.look(270, -70, 25)
	tas.wait_until_pos("z", -77.85)
	tas.jump(25)
	tas.wait_until_pos("z", -74.6) -- actually past the ledge
	tas.lock_move(270)
	tas.lock_look_at(tas.nearest("stairs"), 10)
	tas.wait(30)
	tas.lock_move(90)
	
	-- grab stairs, resize on close wall, place back down
	tas.wait_until_pos("y", 61.35)
	tas.lock_move(180)
	tas.grab().unlock_look()
	tas.look(90, -66, 1) -- 0.0066x
	tas.ungrab().look(90, 0, 1).grab()
	tas.unlock_look().look(305, -69.8, 1)
	tas.ungrab()
	tas.lock_move(0)
	tas.wait(24) -- wait long enough so that we don't hit the floor
	
	-- go to elevator
	tas.lock_move_to_point(296, -66.5, 1, 0.0)
	tas.wait(80)
	for i = 1, 7 do -- stop chairs from getting in the way
		tas.look_at(tas.nearest("", 1), 1)
		tas.grab()
		tas.look(300, 69, 1)
		tas.ungrab()
	end
	
	tas.wait_until_pos("x", 296.75)
	tas.lock_move(0, 1, 5)
	
	tas.wait_until_checkpoint()
	--tas.reset_checkpoint()
	tas.look(180, 0, 15).lock_move(180).wait(20)
end)

-- 1482 frames
s.section("left/right puzzle ", 3, function() 
	set_speed(3)
	
	-- exit elevator
	tas.unlock_move()
	tas.wait(50)
	tas.move_world(180, 1, 10)
	tas.wait(190)
	tas.lock_move(1.9).ungrab()
	
	tas.wait(25)
	tas.look(5, 0, 10)
	tas.wait_until_airborne()
	tas.wait_until_grounded()
	tas.wait(3)
	tas.lock_move(353)
	tas.jump_when_ready(1)
	
	-- first hallway turn left
	tas.wait_until_pos("z", -48.55)
	tas.lock_move(278.8, 1, 6)
	--tas.wait_until_pos("x", 263.2)
	--tas.lock_move(5, 1, 12)
	tas.wait_until_pos("x", 263.2)
	tas.lock_move(315, 1, 4)
	tas.wait(8)
	tas.lock_move(5, 1, 4)
	tas.look(-5, 0, 5)
	
	-- second hallway turn right
	tas.wait(15)
	tas.wait_until_pos("z", -48.65)
	tas.lock_move(65, 1, 5)
	tas.wait(10)
	tas.lock_move(82.5, 1, 3)
	
	tas.wait_until_pos("x", 275.9)
	local ang = -2.0
	tas.lock_move(ang, 1, 13)
	tas.look(5, 0, 5)
	tas.wait_until_airborne()
	tas.lock_move(ang, 0.9)
	tas.wait(5)
	tas.lock_move(ang, 1)
	tas.wait_until_grounded()
	tas.wait(1)
	tas.jump_when_ready(1)
	
	---- third hallway turn left
	tas.wait(15)
	tas.wait_until_pos("z", -48.55)
	tas.lock_move(278.8, 1, 6)
	
	tas.wait_until_pos("x", 263.2)
	tas.lock_move(315, 1, 4)
	tas.wait(8)
	tas.lock_move(-7, 1, 4)
	
	tas.look(5, 0, 5)
	
	-- fourth hallway turn left
	tas.wait(15)
	tas.wait_until_airborne()
	tas.wait_until_grounded()
	tas.wait(2)
	tas.jump_when_ready(1)
	
	tas.wait_until_pos("z", -48.55)
	tas.lock_move(278.8, 1, 6)
	
	tas.wait_until_pos("x", 263.2)
	tas.lock_move(315, 1, 4)
	tas.wait(8)
	tas.lock_move(5, 1, 4)
	tas.look(-5, 0, 5)
	
	-- fifth hallway turn right
	tas.wait(15)
	tas.wait_until_pos("z", -48.65)
	tas.lock_move(65, 1, 5)
	tas.wait(10)
	tas.lock_move(82.5, 1, 3)
	
	tas.wait_until_pos("x", 275.9)
	tas.lock_move(1, 1, 13)
	tas.look(0, 0, 15)
	
	tas.jump_when_ready(25)
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
	
end)

-- 356 frames
s.section("pool room", 4, function()
	set_speed(4)
	
	--tas.lock_move(0)
	tas.lock_move_to_point(296.8392, 75, 1, 0.0)
	
	-- grab and place cube, then jump on it
	tas.look_at(tas.nearest())
	tas.grab()
	tas.look(1.5, -23, 20)
	tas.ungrab()
	tas.jump(25)
	tas.look(0, -69, 10)
	
	-- box jump
	tas.wait_can_jump()
	tas.hold("Jump")
	tas.grab()
	tas.look(0, -60, 25)
	tas.ungrab()
	tas.release("Jump")
	
	-- jump off it and regrab it
	tas.wait(30)
	tas.wait_can_jump()
	tas.hold("Jump")
	tas.look_at(tas.nearest(), 20)
	tas.grab()
	tas.spin(-15, 1, true, true)
	
	tas.look(0, -18, 10)
	tas.release("Jump")
	tas.wait(35)
	tas.ungrab()
	tas.jump_when_ready(25)
	tas.wait_can_jump()
	tas.wait(1)
	tas.jump_when_ready(25)
	tas.jump_when_ready(25)
	tas.jump_when_ready(3)
	
	-- teleport exitting pool room
	tas.wait_until_pos("z", 80)
	tas.lock_move(0)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 1070 frames
s.section("fake queen piece button room", 5, function()
	set_speed(5)

	tas.lock_move(24.25)
	
	tas.wait_until_pos("z", 89.6)
	tas.lock_move(72, 1, 5)
	tas.look(90, 0, 10)
	
	tas.wait_until_pos("z", 91.16)
	tas.lock_move(78.2)
	
	-- jump onto button, move to doorway once grounded
	tas.lock_look_at_point(316.17, -9.2, 105.25, 20)
	tas.wait_until_pos("x", 313)
	tas.hold("Jump")
	tas.wait(5)
	tas.wait_until_grounded()
	tas.release("Jump")
	tas.lock_move_to_point(318.15, 108.13, 1, 0.0, 6)
	
	-- grab knight and place it on button
	tas.wait_until_grabbable()
	tas.grab()
	tas.unlock_look()
	tas.look_at_point(317, -9.4, 93.3, 5)
	tas.ungrab()
	tas.look(0, 0, 15)
	
	-- turn corner
	tas.wait_until_pos("z", 107.75)
	tas.lock_move(81.5, 1, 6)
	tas.lock_look_at_point(332.11, -42.88, 114.51, 15) -- cube
	
	-- jump into hole
	tas.wait_until_pos("x", 320)
	tas.jump(20)
	
	-- move into back corner to see cube as early as possible
	tas.wait_until_pos("x", 323.3)
	tas.unlock_move()
	tas.lock_move(211)
	
	-- grab cube and place on ceiling
	tas.wait_until_grabbable().grab()
	tas.unlock_look().lock_move(94.6)
	tas.look(95, 52, 4).ungrab()
	tas.lock_look_at(tas.nearest())
	
	-- jump, grab, and place beneath us
	tas.wait(34)
	tas.hold("Jump")
	tas.wait(12)
	tas.grab()
	tas.look(95, -55, 1)
	tas.ungrab()
	tas.unlock_look()
	tas.release("Jump")
	
	-- jump onto and over bed
	tas.look(95, 0, 5)
	tas.wait_can_jump()
	tas.wait(4)
	tas.jump_when_ready(25)
	tas.jump_when_ready(25)
	tas.wait(35)
	tas.jump_when_ready(25)
	tas.lock_look_at(tas.nearest("block"), 10)
	tas.wait(20)
	tas.jump_when_ready(25)
	
	-- grab teleporting cube
	tas.wait_until_grabbable().grab()
	tas.unlock_look().lock_move(163)
	
	------------------------------ black and white checker room
	tas.lock_move(91.5)
	tas.look(135, -40, 45)
	tas.wait_until_pos("x", 496.35)
	tas.lock_move(106, 1, 2)
	tas.hold("Jump")
	tas.wait(5)
	tas.lock_move(180, 1, 3)
	tas.wait_until_pos("z", 116) -- past the lip
	tas.release("Jump")
	tas.lock_move(90)
	
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 1490 frames
s.section("elevator + ending parking lot", 6, function()
	set_speed(6)

	tas.lock_move(89.5)

	-- alarm clock room 630.3800
	tas.look(87.2, -9.454, 15)
	tas.wait_until_interactable()
	tas.grab()
	
	tas.lock_move(162.5)
	tas.wait_until_pos("z", 0) -- actual teleport
	
	tas.look(140, 0, 1)
	tas.wait(15)
	
	tas.lock_move(138.5)
	tas.wait(10)
	
	tas.lock_move(120.75)
	tas.wait(15)
	
	tas.lock_move(131.675)
	tas.wait(12)
	
	tas.lock_move(144)
	tas.wait(25)
	
	tas.lock_move(122.5)
	tas.wait(15)
	
	tas.lock_move(136.3)
	tas.wait(12)
	
	tas.lock_move(149.3)
	tas.wait(15)
	
	tas.lock_move(137.1)
	tas.wait(13)
	
	tas.lock_move(120)
	tas.wait(5)
	
	tas.lock_move(270)
	
	-- teleport exitting elevator maze
	tas.wait_until_pos("z", 90)
	tas.lock_move(90)
	tas.look_at_point(650.735, -40.8, 95.42, 25)
	tas.grab()
	tas.look(90, 0, 15)
	
	tas.wait_until_pos("x", 645)
	tas.jump(25)
	tas.wait_until_pos("x", 650)
	tas.jump(25)
	tas.look(270, 0, 25)
	
	-- enter elevator to parking lot
	tas.wait_until_pos("x", 665.5)
	tas.lock_move(285, 1, 3)
	tas.wait(20)
	tas.lock_move_to_point(679.77, 990, 1, 0.0, 4)
	tas.look(45, 0, 15)
	tas.wait_until_pos("x", 679.51)
	--tas.wait_until_pos("z", 989.74)
	
	tas.lock_move_to_point(650.90, 962.35, 1, 0.0)
	tas.look(225, 0, 15)
	tas.wait(150)
	tas.look(45, 0, 15)
	tas.wait_until_pos("x", 651.15)
	--tas.wait_until_pos("z", 962.6)
	
	tas.lock_move(0)
	tas.wait(7)
	tas.lock_look_at_point(667.79, 58.95, 976.24, 5)
	tas.wait_until_actionable()
	
	tas.grab()
end)

tas.wait(10000)












