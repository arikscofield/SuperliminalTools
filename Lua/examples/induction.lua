-- Written for 1.10.2020.12.10

local tas = require("tas").new()
local s = require("tas.sections").new(tas, 0) -- Change the `0` to the checkpoint that you want to start at; for faster development

tas.level("TestChamber_Live")
tas.record("induction_dump.csv")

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

-- 584 frames
s.section("Start Hallways", 0, function()
	set_speed(0)
	--tas.aim_lead(1)
	
	-- Start room
	tas.lock_move(0.45)
	tas.lock_look_at_point(-13.3, 0.75, 49.5, 15).grab()
	tas.unlock_look().lock_move(180)
	tas.wait_until_pos("z", 44.02)

	-- First Hallway
	--tas.look(180, 0, 150)
	tas.lock_look_at(tas.nearest("", 3), 30)
	tas.wait_until_grabbable().grab()
	tas.look(180, 35.5, 1).ungrab()
	tas.wait(24)
	tas.grab().unlock_look()
	
	tas.look(181, -27.5, 1).ungrab()
	tas.wait(8)
	tas.jump(20)
	tas.wait_can_jump().jump(10)
	
	--tas.wait(25).unlock_move().wait(5000)
	
	tas.wait_until_pos("z", 18.8)
	
	-- Second Hallway
	tas.lock_move(93.6, 1, 5).look_at(tas.nearest("rook"), 10).grab()--.look(90, 0, 20)
	
	tas.look(97, 69.95, 5)
	tas.spin(-125, 1, true, true)
	tas.look(95, -9, 5)
	tas.spin(122, 1, true, true)
	
	tas.wait(40).ungrab()
	tas.wait(17).jump(25)
	tas.wait_can_jump().wait(12).jump(4)
	--tas.unlock_move().wait(5000)
	
	tas.wait_until_pos("x", 4.4).jump()

	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 654 frames
s.section("Second room (bunch of cubes/chess)", 1, function()
	set_speed(1)
	
	tas.lock_move(112.3)

	-- move bottom stack block
	tas.look_at(tas.nearest("=Toy_Block_Chamber_Gameplay"), 1).grab()
	tas.turn(25, 0, 1).ungrab()
	
	-- move small block to make rook ramp
	tas.look_at(tas.nearest("block", 3)).grab()
	tas.look(112.1, -9, 1).ungrab()
	
	-- readjust block in front of doorway
	tas.look_at(tas.nearest("=Toy_Block_Chamber_Gameplay (1)"), 1).grab()
	tas.turn(1, -4.5, 5).ungrab()
	
	-- grab rook and orient it for edgeboost
	tas.look_at(tas.nearest("rook")).grab()
	tas.look(112.1, 69.95, 1)
	tas.spin(-120, 1, false, true)
	tas.look(112.1, -11, 1)
	tas.spin(125, 1, true, true)
	
	-- drop, jump, and edgeboost
	tas.wait(40).ungrab().jump(25)
	tas.wait_can_jump().wait(11).jump(25)
	
	----------------------------------------------- go through doorway
	tas.wait_can_jump().jump(1).lock_move(110, 1, 2).wait(2).lock_move(91, 1, 2)
	
	-- grab small block as base for edge boost in hallway
	tas.look_at(tas.nearest("=Toy_Block_Chamber_Gameplay (3)"), 1).grab()
	tas.look(91, -11.5, 1).ungrab()
	
	-- regrab rook for edge boost in hallway
	tas.look_at(tas.nearest("rook")).grab()
	tas.look(90, -10.5, 1)
	tas.spin(182.8, 1, true, true)
	tas.ungrab()
	
	tas.wait(42)
	tas.jump(15)
	tas.wait_can_jump().wait(1).jump(25)
	
	---------------------------------------------------- Button room
	set_speed(2)
	
	local cube = tas.nearest("=Toy_Block_Chamber_Gameplay", 2)
	local button = {x = 43.5, y = 2.5, z = 12}
	
	tas.lock_move_to_point(46.34, 11.5, 1, 0.0)
	tas.lock_look_at(cube, 100)
	
	tas.wait_until_pos("x", 41.6)
	tas.jump(1)
	tas.wait_until_grabbable()
	tas.grab()
	tas.lock_look_at_point(button.x, button.y, button.z)
	tas.wait(2)
	tas.ungrab()
	tas.wait(1) -- time grab off button so door pushes us
	tas.grab()
	tas.wait(11)
	tas.ungrab()
	local ang = 125 -- angle to the final doorway
	tas.lock_move(ang)
	tas.wait(15)
	tas.grab()
	tas.lock_look_at(cube, 5)
	tas.look(ang, 55, 5) -- look up at ceiling where we drop cube
	tas.ungrab()
	tas.wait(4)
	tas.jump(25)
	
	tas.grab()
	tas.unlock_look()
	tas.look(ang, -15, 10)
	tas.hold_forward()
	tas.unlock_move()
	tas.ungrab()
	tas.wait(20)
	tas.jump(25) -- jump onto cube
	tas.jump_when_ready(5) -- jump cube -> doorway
	tas.wait(4)
	tas.look(180, 0, 6)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
	tas.release_forward()
end)

s.section("skipped", 2, function() end)

-- 640 frames
s.section("Painted chess hallway + left/right hold room", 3, function()
	set_speed(3)
	
	local ang = 183.45
	
	tas.lock_move_to_point(54.85, -17.26, 1, 0.0)
	
	tas.look(173, -5.375, 1).grab()
	tas.look(ang, 55, 1).ungrab()
	
	tas.lock_look_at(tas.nearest())
	tas.wait(30)
	tas.hold("Jump")
	
	tas.wait(9)
	tas.grab().unlock_look().release("Jump")
	tas.spin(-46, 1, false, true)
	tas.look(ang-1, -6, 1)
	tas.spin(-66.5, 1, true, true)

	tas.wait_until_grounded().wait_until_airborne().wait_until_grounded().wait(3)
	tas.ungrab()
	
	-- edge boost
	tas.wait(6)
	tas.jump_when_ready(25)
	tas.wait_can_jump().wait(16).jump(25)
	
	-- cross doorway on the right
	tas.wait_until_pos("z", -16.7)
	tas.lock_move(225, 1, 5)
	tas.wait(13)
	tas.lock_move(188, 1, 5)
	
	
	-- Left/Right hole room
	tas.wait_until_pos("x", 53)
	
	tas.lock_move(180)
	tas.lock_look_at(tas.nearest("pawn"), 25)
	tas.wait_until_grabbable().grab()
	
	tas.jump(1)
	tas.lock_look_at_point(45.0, 5.1, -32.0, 10)
	tas.ungrab().unlock_look()
	tas.look(180, 0, 25)

	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 174 frames
s.section("Cheese Room", 4, function()
	set_speed(4)
	
	local cheese = tas.nearest("=Ramp_Cheese_Common_001")
	tas.lock_move(185)
	tas.aim_lead(1)
	tas.lock_look_at(cheese, 10)
	tas.wait_until_grabbable()
	
	tas.grab() -- grab cheese
	tas.unlock_look()
	tas.unlock_move()
	
	tas.look(125, 65) -- place it under doorway
	tas.ungrab()
	tas.look_at(cheese)
	tas.forward(3) -- move directly under the cheese
	
	tas.wait(8)
	tas.turn(0, 90)
	tas.grab()
	tas.lock_move(220)
	tas.wait(3)
	tas.lock_move(243.6)
	tas.look(221.5, 11.3, 3)
	
	tas.hold("Jump")
	tas.wait(13)
	tas.ungrab()
	tas.wait(10)
	tas.release("Jump")
	
	tas.lock_look_at_point(45.5, 11, -55.4)
	tas.jump_when_ready(25)
	tas.jump_when_ready(25)
	tas.unlock_look()
	tas.lock_move(270)
	tas.look(270, 0, 10)

	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 473 frames
s.section("Hallway + Wooden Plank button room", 5, function()
	set_speed(5)
	
	tas.lock_move(263.4)
	-- first turn
	tas.wait_until_pos("x", 33.7)
	tas.lock_move(189, 1, 6).look(180, 0, 15)
	
	-- preapre to grab cube
	tas.look(165, 0, 10)
	tas.wait_until_grabbable()
	tas.lock_move_to_point(32.1, -86.5)
	
	-- move cube out of the way
	tas.grab()
	tas.wait(4)
	tas.turn(-30, 0, 1)
	tas.ungrab()
	
	-- grab plank
	tas.lock_look_at(tas.nearest("=Window_Board_002_Kitchen_Prop"), 1)
	tas.wait(5).wait_until_grabbable().grab()
	tas.look(50, 0, 1).ungrab().wait(5).grab()
	tas.lock_look_at_point(29.2, 12.425, -71.63, 5)
	tas.spin(65, 5)
	tas.wait(5)
	tas.ungrab().unlock_look()
	
	-- regrab block
	tas.look_at(tas.nearest("block")).grab()
	tas.spin(15, 1, false, true)
	tas.look(180, -8, 12).ungrab()
	
	-- grab another plank and rotate it for edge boost
	tas.lock_look_at(tas.nearest("=Window_Board_003_Kitchen_Prop"), 5).grab().unlock_look()
	tas.spin(-15, 1, false, true)
	tas.look(180, 69, 1)
	tas.spin(-90, 1, false, true)
	tas.look(180, 20.5, 1)
	
	-- drop plank on back side of cube for edge boost
	tas.wait_until_pos("z", -71.4)
	tas.ungrab()
	tas.look(180, -20, 10)
	tas.wait(25)
	tas.jump(25)
	tas.wait_can_jump().jump(20)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 317 frames
s.section("Cracked window room", 6, function()
	set_speed(6)
	
	local cube = tas.nearest()
	
	-- resize cube
	tas.lock_move_to_point(27.33, -91, 1, 0.0)
	tas.look_at(cube).grab()
	tas.turn(-110, 0).ungrab()
	tas.lock_look_at(cube)
	
	-- jump and place on button
	tas.wait_until_pos("z", -89.85)
	tas.hold("Jump")
	tas.wait(11)
	tas.lock_move_to_point(31.8, -93, 1, 0.0)
	tas.wait(7)
	tas.grab()
	tas.look_at_point(18.85, 7.25, -88.5)
	tas.lock_move_to_point(31.8, -93, 1, 0.0)
	tas.ungrab().unlock_look().release("Jump")
	
	tas.wait(25)
	tas.look(125, 0, 15)
	tas.wait_until_pos("x", 31.45)
	tas.lock_move(180, 1, 6)
	tas.look(180, 0, 20)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 244 frames
s.section("Button over wall room", 7, function()
	set_speed(7)
	
	tas.lock_move(180)
	tas.look_at(tas.nearest(), 5)
	tas.grab()
	tas.look(156, 58, 10)
	tas.ungrab()
	tas.look(180, 0, 50)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 389 frames
s.section("Hallway before exit sign room", 8, function()
	set_speed(8)
	
	tas.lock_move(177.075).look(177, 0, 30)
	
	tas.wait_until_pos("z", -145.68)
	tas.lock_move(96.9, 1, 5).look(90, 0, 20)
	
	tas.wait_until_pos("z", -147.10)
	tas.lock_move(90)
	
	--tas.wait_until_pos("x", 42.0)
	--tas.jump(1)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 383 frames
s.section("Exit sign room", 9, function()
	set_speed(9)
	
	local sign = tas.nearest()
	
	-- resize sign
	tas.lock_move(90)
	tas.look_at(sign)
	tas.grab()
	tas.spin(90)
	tas.turn(0, -17, 10)
	tas.wait(5)
	tas.ungrab()
	tas.wait(10)
	tas.jump(25)
	tas.look_at(sign, 30)
	tas.grab()
	tas.look(90, -10, 5)
	tas.ungrab()
	tas.look_at(sign, 55)
	tas.grab()
	tas.look(90, 25, 10)
	tas.spin(-5)
	tas.ungrab()
	tas.jump(20)
	tas.look_at(sign, 18)
	tas.grab()
	tas.look(270, 15, 10)
	tas.spin(-3)
	tas.wait(15)
	tas.ungrab()
	
	-- past first doorway
	tas.wait_until_pos("x", 64.5)
	tas.lock_move(161.8, 1, 5).look(163, 0, 20)
	
	tas.wait_until_pos("x", 67.45)
	tas.lock_move(180, 1, 1).look(180, 0, 10)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 680 frames
s.section("Hallway + final cheese/button room", 10, function()
	set_speed(10)
	
	tas.lock_move(179.5)
	
	-- into the button room - prepare to grab cheese
	tas.wait_until_pos("z", -185.1)
	tas.lock_move(138, 1, 2).look(83.025, -10.478, 20)
	
	-- grab cheese, spin, and place it against wall
	tas.wait(56).grab()
	tas.spin(-140, 1, false, true)
	tas.look(139.5, 39, 1).ungrab()
	tas.look(140, 0, 10)
	
	-- wait until colliding with cheese, move into it a bit
	--tas.wait(43)
	tas.wait(33)
	tas.lock_move(110, 1, 1)
	tas.wait(9)
	tas.lock_move(141.3, 1, 1)
	
	-- past first doorway
	tas.wait_until_pos("z", -198.85)
	tas.lock_move(131.67, 1, 1)
	
	-- past second doorway
	tas.wait_until_pos("x", 84.3)
	tas.lock_move(180, 1, 3)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 392 frames
s.section("Final hallway", 11, function()
	set_speed(11)
	
	tas.lock_move(180)
	tas.wait_until_pos("z", -219.85)
	tas.jump(50)
	tas.unlock_move()
	tas.unlock_look()
	tas.turn(0, -80, 100)
	tas.wait(500)
end)







