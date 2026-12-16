using System.Collections.Generic;
using LabApi.Features.Wrappers;
using PlayerRoles.FirstPersonControl;
using UnityEngine;

namespace ChaosChess.Input;

public struct ArcadeInputState
{
    public bool UpHeld;
    public bool DownHeld;
    public bool LeftHeld;
    public bool RightHeld;
    public bool ActionHeld;
    public bool ExitHeld;

    public bool UpPressed;
    public bool DownPressed;
    public bool LeftPressed;
    public bool RightPressed;
    public bool ActionPressed;
    public bool JumpPressed;
    public bool ExitPressed;

    public float MouseDeltaYaw;
    public float MouseDeltaPitch;
    public float CurrentYaw;
    public float CurrentPitch;
    public bool VirtualCursorEnabled;
}

public sealed class ArcadeInputManager
{
    private const float HoldGraceSeconds = 0.12f;
    private const float MinMoveThreshold = 0.0028f;

    private sealed class PlayerBuffer
    {
        public float UpGrace;
        public float DownGrace;
        public float LeftGrace;
        public float RightGrace;

        public bool UpHeld;
        public bool DownHeld;
        public bool LeftHeld;
        public bool RightHeld;

        public bool ActionLatched;
        public bool JumpLatched;
        public bool ExitLatched;

        public bool HasPosSample;
        public Vector3 AnchorPos;
        public Vector3 LastPos;
        public float IgnoreMoveUntil;

        public bool HasMouseSample;
        public float LastYaw;
        public float LastPitch;
        public float IgnoreMouseUntil;
    }

    private readonly Dictionary<ReferenceHub, PlayerBuffer> _buffers = new Dictionary<ReferenceHub, PlayerBuffer>();
    private readonly Config _config;

    public ArcadeInputManager(Config config)
    {
        _config = config;
    }

    public void RemovePlayer(Player player)
    {
        if (player?.ReferenceHub != null)
            _buffers.Remove(player.ReferenceHub);
    }

    public void NotifyActionPressed(Player player)
    {
        if (player?.ReferenceHub == null)
            return;
        GetOrCreate(player.ReferenceHub).ActionLatched = true;
    }

    public void NotifyJumpPressed(Player player)
    {
        if (player?.ReferenceHub == null)
            return;
        GetOrCreate(player.ReferenceHub).JumpLatched = true;
    }

    public void NotifyExitPressed(Player player)
    {
        if (player?.ReferenceHub == null)
            return;
        GetOrCreate(player.ReferenceHub).ExitLatched = true;
    }

    public void ResetSessionTracking(Player player)
    {
        if (player?.ReferenceHub == null)
            return;

        var hub = player.ReferenceHub;
        var buf = GetOrCreate(hub);
        buf.UpGrace = buf.DownGrace = buf.LeftGrace = buf.RightGrace = 0f;
        buf.UpHeld = buf.DownHeld = buf.LeftHeld = buf.RightHeld = false;
        buf.ActionLatched = buf.JumpLatched = buf.ExitLatched = false;
        buf.IgnoreMoveUntil = Time.time + 0.12f;
        buf.HasMouseSample = false;
        buf.HasPosSample = false;

        if (hub.roleManager.CurrentRole is IFpcRole fpc && fpc.FpcModule.ModuleReady)
        {
            buf.LastYaw = fpc.FpcModule.MouseLook.CurrentHorizontal;
            buf.LastPitch = fpc.FpcModule.MouseLook.CurrentVertical;
            buf.HasMouseSample = true;

            Vector3 pos = fpc.FpcModule.Position;
            buf.AnchorPos = pos;
            buf.LastPos = fpc.FpcModule.Motor.ReceivedPosition.Position;
            buf.HasPosSample = true;
        }
    }

    public ArcadeInputState ConsumeFrame(Player player, float dt, bool recenterPitchIfExtreme)
    {
        var state = new ArcadeInputState
        {
            VirtualCursorEnabled = _config.EnableVirtualMenuCursor
        };

        if (player?.ReferenceHub == null)
            return state;

        var hub = player.ReferenceHub;
        var buf = GetOrCreate(hub);

        state.ActionPressed = buf.ActionLatched;
        state.ActionHeld = buf.ActionLatched;
        state.JumpPressed = buf.JumpLatched;
        state.ExitPressed = buf.ExitLatched;
        state.ExitHeld = buf.ExitLatched;

        buf.ActionLatched = false;
        buf.JumpLatched = false;
        buf.ExitLatched = false;

        if (hub.roleManager.CurrentRole is IFpcRole fpc && fpc.FpcModule.ModuleReady)
        {
            float yaw = fpc.FpcModule.MouseLook.CurrentHorizontal;
            float pitch = fpc.FpcModule.MouseLook.CurrentVertical;

            if (!buf.HasMouseSample || (Time.time < buf.IgnoreMouseUntil && Mathf.Abs(pitch) < 40f))
            {
                buf.LastYaw = yaw;
                buf.LastPitch = pitch;
                buf.HasMouseSample = true;
                buf.IgnoreMouseUntil = 0f;
            }
            else
            {
                float dyaw = Mathf.DeltaAngle(buf.LastYaw, yaw);
                float dpitch = pitch - buf.LastPitch;
                state.MouseDeltaYaw = dyaw;
                state.MouseDeltaPitch = dpitch;
                buf.LastYaw = yaw;
                buf.LastPitch = pitch;

                if (recenterPitchIfExtreme && Time.time >= buf.IgnoreMouseUntil && Mathf.Abs(pitch) > 76f)
                {
                    fpc.FpcModule.ServerOverrideRotation(new Vector2(0f, yaw));
                    // Keep the old sample until the recenter arrives.
                    buf.IgnoreMouseUntil = Time.time + 0.45f;
                    pitch = 0f;
                }
            }

            state.CurrentYaw = yaw;
            state.CurrentPitch = pitch;

            Vector3 recvPos = fpc.FpcModule.Motor.ReceivedPosition.Position;
            if (!buf.HasPosSample)
            {
                buf.AnchorPos = fpc.FpcModule.Position;
                buf.LastPos = recvPos;
                buf.HasPosSample = true;
            }
            else if (Time.time >= buf.IgnoreMoveUntil)
            {
                Vector2 deltaXZ = new Vector2(recvPos.x - buf.LastPos.x, recvPos.z - buf.LastPos.z);
                if (deltaXZ.magnitude >= MinMoveThreshold)
                {
                    buf.LastPos = recvPos;
                    Vector2 dir = deltaXZ.normalized;

                    Vector3 fwd3 = hub.transform.forward;
                    Vector2 fwd = new Vector2(fwd3.x, fwd3.z);
                    if (fwd.sqrMagnitude < 1e-5f) fwd = Vector2.up;
                    fwd.Normalize();
                    Vector2 right = new Vector2(fwd.y, -fwd.x);

                    float fwdDot = Vector2.Dot(dir, fwd);
                    float rightDot = Vector2.Dot(dir, right);

                    if (fwdDot > 0.40f) { buf.UpGrace = HoldGraceSeconds; buf.DownGrace = 0; }
                    if (fwdDot < -0.40f) { buf.DownGrace = HoldGraceSeconds; buf.UpGrace = 0; }
                    if (rightDot > 0.40f) { buf.RightGrace = HoldGraceSeconds; buf.LeftGrace = 0; }
                    if (rightDot < -0.40f) { buf.LeftGrace = HoldGraceSeconds; buf.RightGrace = 0; }

                    Vector2 driftXZ = new Vector2(recvPos.x - buf.AnchorPos.x, recvPos.z - buf.AnchorPos.z);
                    float maxDrift = Mathf.Clamp(_config.AnchorMaxDrift, 0.25f, 1.5f);
                    if (driftXZ.magnitude > maxDrift)
                    {
                        fpc.FpcModule.ServerOverridePosition(buf.AnchorPos);
                        buf.LastPos = buf.AnchorPos;
                        buf.IgnoreMoveUntil = Time.time + 0.07f;
                    }
                }
            }
            else
            {
                buf.LastPos = recvPos;
            }
        }

        buf.UpGrace = Mathf.Max(0f, buf.UpGrace - dt);
        buf.DownGrace = Mathf.Max(0f, buf.DownGrace - dt);
        buf.LeftGrace = Mathf.Max(0f, buf.LeftGrace - dt);
        buf.RightGrace = Mathf.Max(0f, buf.RightGrace - dt);

        bool nowUp = buf.UpGrace > 0f;
        bool nowDown = buf.DownGrace > 0f;
        bool nowLeft = buf.LeftGrace > 0f;
        bool nowRight = buf.RightGrace > 0f;

        state.UpPressed = nowUp && !buf.UpHeld;
        state.DownPressed = nowDown && !buf.DownHeld;
        state.LeftPressed = nowLeft && !buf.LeftHeld;
        state.RightPressed = nowRight && !buf.RightHeld;

        state.UpHeld = buf.UpHeld = nowUp;
        state.DownHeld = buf.DownHeld = nowDown;
        state.LeftHeld = buf.LeftHeld = nowLeft;
        state.RightHeld = buf.RightHeld = nowRight;

        return state;
    }

    private PlayerBuffer GetOrCreate(ReferenceHub hub)
    {
        if (!_buffers.TryGetValue(hub, out var buf))
        {
            buf = new PlayerBuffer();
            _buffers[hub] = buf;
        }
        return buf;
    }
}
