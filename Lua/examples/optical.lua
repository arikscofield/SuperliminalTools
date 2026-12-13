-- Written for 1.10.2020.12.10

local tas = require("tas").new()
local s = require("tas.sections").new(tas, 0) -- Change the `0` to the checkpoint that you want to start at; for faster development

tas.level("Optical_Live")
tas.record("optical_dump.csv")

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

-- 578 frames
s.section("Bedroom + Hallways", 0, function()
	set_speed(0)
	
	-- Starting Room
	tas.lock_move(86).look(90, 0, 1)
	
	-- Turn left out of room
	tas.wait_until_pos("x", -155)
	tas.lock_move(6.5, 1, 7).look(0, 0, 25)
	
	-- Turn right towards reception
	tas.wait_until_pos("z", -46.35)
	tas.lock_move(79.4, 1, 5).look(80, 0, 20)
	
	-- Jump over fire extiguisher
	tas.wait_until_pos("x", -146.75)
	tas.jump(20)
	tas.wait_until_grounded()
	
	-- Go towards first doorway
	tas.lock_move(65.75, 1, 2)
	
	-- Go towards second doorway
	tas.wait_until_pos("x", -138)
	tas.lock_move(57.3, 1, 1)
	
	-- Go down hallway towards checkpoint
	tas.wait_until_pos("x", -135.9)
	tas.lock_move(6.55, 1, 6).look(6, 0, 25)
	
	-- Turn into checkpoint wall
	tas.wait_until_pos("z", -29.75)
	tas.lock_move(90, 1, 6)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 816 frames
s.section("Illusion Hallways", 1, function()
	set_speed(1)
	
	-- First hallway
	tas.lock_move(86.5)
	
	-- Turn left
	tas.wait_until_pos("x", -117.3)
	tas.lock_move(9.5, 1, 5).look(9, 0, 20)
	
	-- Turn right into doorway hallway
	tas.wait_until_pos("z", -17.45)
	tas.lock_move(80.5, 1, 5)
	
	-- TODO: find good edge boosts with door and sign
	
	-- Grab door and resize on right wall
	tas.lock_look_at(tas.nearest(), 10).grab()
	tas.look(210, -30, 5).ungrab()
	tas.wait(35)
	tas.grab()
	
	-- Place door in trash can
	tas.spin(160, 1, false, true)
	tas.lock_look_at_point(-114.3, 1.37, -15.15, 10)
	tas.ungrab().unlock_look()
	
	-- Go straight ahead when possible
	tas.wait_until_pos("z", -16.2)
	tas.lock_move(90)
	
	-- Readjust a tiny bit right
	tas.wait_until_pos("x", -108.5)
	tas.lock_move(108.5, 1, 2).look(109, 0, 20)
	
	-- Turn right towards extruding illusion
	tas.wait_until_pos("x", -105.5)
	tas.lock_move(169, 1, 5).look(169, 0, 25)
	
	-- Turn left into painted wall illusion room
	tas.wait_until_pos("z", -27.55)
	tas.lock_move(95.25, 1, 5).look(96, 1, 20)
	
	-- Turn right towards sign room
	tas.wait_until_pos("x", -90.35)
	tas.lock_move(165.5, 1, 5).look(165.5, 0, 15)
	
	-- Straighted out when possible
	tas.wait_until_pos("x", -89.3)
	tas.lock_move(180)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 685 frames
s.section("Sign room", 2, function()
	set_speed(2)
	tas.aim_lead(1)
	
	local sign = tas.nearest("sign", 2)
	tas.lock_move(186.5)
	tas.lock_look_at(sign)
	
	local ang1 = 219.7
	tas.wait_until_pos("z", -51.3)
	tas.lock_move(ang1)
	
	tas.wait_until_grabbable()
	tas.grab() -- grab sign
	
	-- drop and regrab sign against close wall
	tas.look(323, -10)
	tas.ungrab()
	tas.wait(1)
	tas.grab()
	
	-- resize sign against floor
	for i = 1, 3 do
		tas.look(ang1, -40)
		tas.ungrab()
		tas.wait(5)
		tas.grab()
	end
	
	-- place sign up on wall ahead then regrab it
	tas.look(216.5, 42.6)
	tas.ungrab()
	tas.wait(33)
	tas.grab()
	tas.unlock_look()
	
	-- rotate the sign correctly
	tas.look(ang1, 0)
	tas.spin(35)
	tas.look(ang1, 40)
	tas.spin(-30)
	tas.wait(4)
	
	-- straight-ahead; place sign and jump on it
	local ang2 = 182
	tas.lock_move(ang2)
	tas.look(ang2, -15)
	tas.wait(13)
	tas.hold("Jump")
	tas.wait(2)
	tas.ungrab()
	tas.wait(15)
	tas.release("Jump")
	tas.look(182, -70, 10)
	tas.wait(20)
	
	-- Jump onto cart and regrab sign beneath us
	tas.hold("Jump")
	tas.grab()
	
	tas.lock_move(181)
	tas.look(170, -50, 5)
	tas.spin(8)
	tas.wait(5)
	tas.release("Jump")
	tas.jump_when_ready(20)
	tas.lock_move(170)
	tas.ungrab()
	
	-- jump off of sign and regrab it
	tas.look(170, -70, 15)
	tas.wait(30)
	tas.hold("Jump")
	tas.wait(5)
	tas.grab()
	tas.wait(20)
	tas.release("Jump")
	
	-- go towards end doorway
	tas.jump_when_ready(20)
	tas.lock_move(174.6)
	tas.look(174.6, -30, 10)
	
	-- todo: use sign to jump on
	tas.wait_until_pos("z", -87.3)
	tas.jump(25)
	tas.jump_when_ready(25)
	tas.wait(35)
	tas.lock_move(180)

	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
	tas.aim_lead(0)
end)

-- 616 frames
s.section("Parkour", 3, function()
	set_speed(3)
	
	tas.lock_move(192.4) -- Through the first doorway

	-- Sofa edge boost
	tas.wait_until_pos("z", -36.96)
	tas.jump(1) -- Onto the sofa
	tas.wait_until_grounded()
	tas.lock_move(177.5) -- To avoid the door
	tas.jump_when_ready(5) -- Edge boost
	tas.lock_move(180)

	-- To the painting
	tas.wait_until_pos("z", -48)
	tas.lock_move(192) -- Towards the painting
	tas.jump(5) -- Onto the sofa
	tas.jump_when_ready(5) -- Onto the painting

	-- To the doorway
	tas.wait_until_grounded()
	tas.lock_move(180)
	tas.wait(13)
	tas.unlock_move()
	tas.hold_move(0.2, 1) -- Move slightly into the wall in order to get a full jump
	tas.look(120, 0, 2) -- Turn roughly towards the doorway to direct the jump's momentum
	tas.hold("Jump")
	tas.hold_move(0, 1)
	tas.lock_look_at_point(12.55, 2, -55.25, 3) -- Keep facing the doorway
	--tas.speed(1)
	tas.wait_until_pos("x", 12.4) -- About to land
	tas.unlock_look()
	tas.release("Jump")
	tas.look(157, 0, 5) -- Turn towards the cart

	-- Resetting to checkpoint does not seem preferable, as whilst you reach the cart faster, ledge grabs aren't enabled for you to get onto it during this first jump, and re-enabling them (e.g. by moving close to the other carts) would likely take too long
	set_speed(3.1)

	-- To the cart
	tas.wait_until_pos("z", -56.8)
	tas.jump(5) -- Onto the cart
	tas.wait_until_grounded()

	-- To the thin ledge
	tas.hold_move(-0.1, 1) -- Move slightly to the left to get closer to the wall
	tas.look(160, 0)
	tas.jump_when_ready(3)
	tas.hold_move(0, 1)
	tas.wait_until_pos("z", -61.7)
	tas.look(60, 0, 5) -- Look around the corner and into the wall to land on the thin ledge

	-- To the lamp
	tas.wait_until_grounded()
	tas.look(90)
	tas.lock_move(90, 0.58) -- Move slowly enough to stay on the ledge
	tas.wait_until_pos("x", 16.1)
	tas.lock_move(60, 0.9) -- Move around the corner (credits to Arok's original script for these magical values)
	tas.look(80)
	tas.wait_until_pos("x", 16.4)
	tas.unlock_move()
	tas.hold_move(0, 1)
	tas.jump(5) -- Onto the lamp

	-- To the ledge
	tas.wait_until_grounded()
	--tas.look(82) -- In the direction of the ledge
	tas.lock_move(82).look(75)
	tas.jump(5)
	tas.wait(23)
	--tas.look(75) -- Turn to get the ledge grab
	tas.wait_until_grounded()

	-- To the doorway
	tas.lock_move(102) -- Closest to 90 which stays on the ledge, making the player "bounce" along it for an easy edge boost
	tas.look(90)
	tas.wait_can_jump()
	tas.lock_move(135) -- To the doorway
	tas.jump(1) -- Edge boost
	tas.wait_until_pos("z", -62.5)
	tas.lock_move(90) -- To the checkpoint
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

s.section("skipped", 4, function() end)

-- 632 frames
s.section("Painted door room", 5, function()
	set_speed(5)
	
	-- turn around and grab cube
	tas.lock_move(86.7)
	tas.look(258, -24, 1)
	tas.wait(20)
	tas.wait_until_grabbable()
	tas.grab()
	tas.spin(-25)
	tas.look(86.7, -15, 20)
	
	-- turn towards the ledge
	tas.wait_until_pos("x", 37)
	tas.hold_forward()
	tas.unlock_move()
	tas.look(26, -15, 6)
	tas.lock_move_to_point(42.7969, -53.7448, 1, 0.001)
	tas.release_forward()
	tas.look(47.6, -16.5, 35)
	
	-- drop cube and jump on it, then the ledge
	tas.ungrab()
	tas.wait(4)
	tas.jump(25)
	tas.jump_when_ready(25)
	tas.wait_until_grounded()
	tas.look(132, -15, 10)
	
	tas.wait_until_pos("z", -53.8)
	tas.unlock_move()
	
	--------------- grab the door painting
	tas.wait_until_grabbable()
	set_speed(5.5)
	tas.grab()
	tas.lock_move(131)
	tas.wait(1)
	tas.ungrab()
	tas.wait(7)
	tas.jump(25)
	
	tas.wait_until_grounded()
	tas.lock_move(134.9)
	
	local sign = tas.nearest("sign")
	tas.lock_look_at(sign, 15)
	tas.grab()
	tas.spin(-49)
	
	for i = 1, 5 do
		tas.look(134, -30, 3)
		tas.ungrab()
		tas.wait(15)
		tas.grab()
	end
	
	tas.look(134, 25, 5)
	tas.ungrab()
	tas.wait(23)
	tas.grab()
	tas.unlock_look()
	
	tas.wait_until_pos("z", -65.6)
	tas.unlock_move()
	tas.hold_forward()
	tas.look(71, -46, 7)
	tas.lock_move(71)
	tas.release_forward()
	tas.wait(10)
	tas.jump(20)
	tas.wait_can_jump()
	tas.jump(20)
	tas.ungrab()
	tas.wait(10)
	tas.lock_move(78)
	tas.wait(26)
	tas.jump_when_ready(20)

	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
end)

-- 630 frames
s.section("Big king room", 6, function()
	set_speed(6)
	
	-- move into big room
	tas.lock_move(51)
	tas.wait(50)
	tas.lock_move_to_point(185.3148, -49.5412, 1, 0.05)
	tas.look(160.77, 51.4, 150)
	
	-- grab cube
	tas.wait_until_grabbable()
	tas.grab()
	local ang = 348
	tas.lock_move(ang)
	tas.look(ang, -30)
	tas.ungrab()
	local cube = tas.nearest()
	tas.lock_look_at(cube)
	tas.wait(5)
	tas.grab()
	
	-- resize against floor
	for i = 1, 3 do
		tas.look(ang, -30)
		tas.ungrab()
		tas.wait(5)
		tas.grab()
	end
	
	-- place cube in final position
	tas.look(ang, -10.5, 1)
	tas.ungrab()
	tas.unlock_look()
	tas.look(0, 0)
	
	-- jump on cube
	tas.wait(5)
	tas.jump(25)
	tas.wait_can_jump()
	tas.hold("Jump")
	tas.wait(21)
	tas.look(180, 0, 2)
	
	-- grab king
	tas.unlock_move()
	tas.release("Jump")
	tas.wait_until_grabbable()
	tas.grab()
	tas.lock_move(180)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
	tas.unlock_move()
end)

-- 890 frames
s.section("Catwalk", 7, function()
	set_speed(7)

	tas.look(179.6)
	tas.hold_forward()
	tas.wait_until_pos("x", 100) -- world teleport
	tas.turn(-0.4, 0, 5)
	
	-- turn on catwalk
	tas.wait_until_pos("z", -54.6)
	tas.look(273.5, 0, 5)
	
	tas.wait_until_checkpoint()
	tas.reset_checkpoint()
	tas.release_forward()
end)

-- 489 frames
s.section("Moon room", 8, function()
	set_speed(8)

	tas.lock_move(178.35)
	tas.wait_until_pos("z", -742.5)
	tas.lock_move(156)
	tas.look(181.65, 28.535, 20)
	
	-- grab moon
	tas.wait_until_grabbable()
	tas.lock_move(116.8)
	tas.grab()
	tas.spin(90)
	tas.ungrab()
	
	-- grab doorway
	tas.look(182.9, 32)
	tas.grab()
	tas.turn(0, 90)
	tas.unlock_move()
	tas.ungrab()
	tas.wait(4)
	tas.jump(1)
	tas.wait(4)
	tas.grab()
	
	tas.turn(90, -90)
	tas.hold_forward()
	tas.spin(-20)
	tas.wait(5)
	tas.ungrab()
	tas.wait_until_pos("x", 0) -- world teleport
	tas.lock_move(359.7)
	tas.release_forward()
	tas.look(0, 0, 100)
	
	tas.wait_until_pos("z", -134.5)
end)

tas.unlock_move().look(180, 0, 25)
tas.wait(5000)














