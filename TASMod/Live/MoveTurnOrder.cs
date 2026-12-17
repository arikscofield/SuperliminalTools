using UnityEngine;

namespace SuperliminalTools.TASMod.Live;

/// <summary>
/// Works out, from what the game actually did, whether FPSInputController builds the
/// world move direction from the player's yaw BEFORE or AFTER MouseLook applied this
/// frame's turn. Both are plain Update()s on the player with no script execution order
/// between them, so Unity is free to run them either way round, and the order can change
/// within a session (a behaviour that gets disabled and re-enabled moves to the end of
/// Unity's update list). tas.lock_move_comp() only needs to rotate the lock's axes when
/// the move sees the turn; doing it when it doesn't causes the very error it is meant
/// to remove.
///
/// Sampled once per frame in DemoRecorder.LateUpdate (after both Updates). Only frames
/// that both turn and move can tell the two orders apart; every such frame updates the
/// result, so a change in order is picked up on the next turning frame. Read-only: it
/// never touches game state.
/// </summary>
internal static class MoveTurnOrder
{
    /// <summary>true = move uses the post-turn yaw, false = pre-turn yaw, null = not seen yet.</summary>
    public static bool? MoveSeesTurn { get; private set; }

    private static bool _havePrev;
    private static float _prevYaw;

    // Smallest turn (degrees) that tells the two cases apart reliably.
    private const float MinTurn = 0.05f;

    public static void Reset()
    {
        MoveSeesTurn = null;
        _havePrev = false;
    }

    public static void Sample()
    {
        var p = GameManager.GM != null ? GameManager.GM.player : null;
        if (p == null) { _havePrev = false; return; }

        float yaw = p.transform.eulerAngles.y;
        float prev = _prevYaw;
        bool hadPrev = _havePrev;
        _prevYaw = yaw;
        _havePrev = true;
        if (!hadPrev) return;

        float turn = Mathf.DeltaAngle(prev, yaw);
        if (Mathf.Abs(turn) < MinTurn) return;

        var fps = p.GetComponent<FPSInputController>();
        var motor = p.GetComponent<CharacterMotor>();
        if (fps == null || motor == null) return;

        Vector3 dir = fps.directionVector;
        Vector3 world = motor.inputMoveDirection;
        world.y = 0f;
        if (dir.sqrMagnitude < 1e-6f || world.sqrMagnitude < 1e-6f) return;

        float got = Yaw(world);
        float after = Yaw(p.transform.rotation * dir);
        float before = Yaw(Quaternion.Euler(0f, prev, 0f) * dir);
        float errAfter = Mathf.Abs(Mathf.DeltaAngle(got, after));
        float errBefore = Mathf.Abs(Mathf.DeltaAngle(got, before));

        // Needs a clear winner: an external force (PlayerBuff) or anything else bending
        // the direction leaves both errors large, and then this frame says nothing.
        bool? seen = null;
        if (errAfter < 0.01f && errBefore > 0.5f * Mathf.Abs(turn)) seen = true;
        else if (errBefore < 0.01f && errAfter > 0.5f * Mathf.Abs(turn)) seen = false;
        if (seen == null || seen == MoveSeesTurn) return;

        MoveSeesTurn = seen;
        Debug.Log("[TAS] move direction uses the " + (seen.Value ? "post" : "pre")
            + "-turn yaw (frame " + Time.renderedFrameCount + "); lock_move_comp "
            + (seen.Value ? "rotates" : "leaves") + " move-lock axes");
    }

    private static float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
}
