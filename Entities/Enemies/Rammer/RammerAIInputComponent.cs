using System;
using System.Collections.Generic;
using System.Linq;
using CarGame.Entities.Player;
using CarGame.Systems.Blackboards;
using CarGame.Utils.Debug;
using Godot;
using Godot.Collections;

namespace CarGame.Entities.Rammer;

[GlobalClass]
public partial class RammerAIInputComponent : Node
{
	private readonly record struct MovementInfo(Vector2 Direction, float LimitSpeedFactor, bool WantsJump, bool WantsBoost);
	private enum RammerStates
	{
		SEEKING,
		CHARGING
	}

	[Export] public BlackboardComponent Blackboard;
	[Export] public EnemyBase Owner;
	[Export] public MovementConfig MovementConfig;
	[Export(PropertyHint.Range, "0,100,1,suffix:m")] public float MinFollowRange;
	[Export(PropertyHint.Range, "0,100,1,suffix:m")] public float MaxFollowRange;
	[Export(PropertyHint.Range, "0,50,0.1,suffix:m")] public float SeekReachedSensitivity;
	[Export(PropertyHint.Range, "0,100,0.1,suffix:m")] public float SlowdownRadius;
	[Export(PropertyHint.Range, "0,1,0.01,suffix:%")] public float SpeedSlowdownMinRatio;
	[Export(PropertyHint.Range, "0,20000,1.0,suffix:ms")] public float SeekMaxLifetime;
	[Export(PropertyHint.Range, "0,90,0.1,radians_as_degrees")] public float AttackFromFrontAngleRange;
	[Export(PropertyHint.Range, "0,100,1,suffix:m")] public float ApproachDistance;
	[Export(PropertyHint.Range, "0,50,0.1,suffix:m")] public float ChargeReachedSensitivity;
	[Export(PropertyHint.Range, "0,100,0.1,suffix:s")] public float ChargeTime;
	[Export(PropertyHint.Range, "0,20,0.1,suffix:m")] public float ChargeOvershoot;

	private readonly Queue<Vector2> _seekOffsets = new();
	private ulong seekPickedAtMsec;
	private RammerStates _currentState;
	private Timer _chargeTimer;

	public Vector3 CurrentSeekPosition => ToWorld(_seekOffsets.Peek());
	public Vector3 ChargePosition;

	private Vector3 ToWorld(Vector2 offset) => Owner.Target.GlobalPosition + new Vector3(_seekOffsets.Peek().X, 0, _seekOffsets.Peek().Y).Rotated(Vector3.Up, Owner.Target.GlobalRotation.Y);
	public override void _Ready()
	{
		base._Ready();
		_chargeTimer = new Timer()
		{
			Autostart = false,
			OneShot = true,
			WaitTime = ChargeTime
		};
		AddChild(_chargeTimer);
		_chargeTimer.Owner = this;
		_chargeTimer.Timeout += () => _currentState = RammerStates.SEEKING;
	}

	public override void _PhysicsProcess(double delta)
	{
		if (Engine.IsEditorHint()) return;
		if (Blackboard == null) return;
		if (Owner.Target == null) return;

		TickState(out MovementInfo movementInfo);

		Blackboard.Input.MoveInput = movementInfo.Direction;
		Blackboard.Input.SpeedLimitFactor = movementInfo.LimitSpeedFactor;
		Blackboard.Input.WantsJump = movementInfo.WantsJump;
		Blackboard.Input.WantsBoost = movementInfo.WantsBoost;

		if (Input.IsActionJustPressed("jump"))
			Blackboard.Input.LastJumpInputTime = Time.GetTicksMsec() / 1000.0f;

		DebugDrawGizmos();
	}

	private void TickState(out MovementInfo movementInfo)
	{
		movementInfo = default;
		switch (_currentState)
		{
			case RammerStates.SEEKING:
				TickSeekState();
				CalculateSeekMovement(out movementInfo);
				break;

			case RammerStates.CHARGING:
				TickChargeState();
				CalculateChargeMovement(out movementInfo);
				break;

			default:
				break;
		}
	}

	private void TickSeekState()
	{
		ulong now = Time.GetTicksMsec();
		bool hasSeekTarget = _seekOffsets.Count > 0;
		bool expired = SeekMaxLifetime > 0 && now - seekPickedAtMsec >= SeekMaxLifetime;

		if (!hasSeekTarget || expired)
		{
			PickNewSeekTarget();
			return;
		}

		if (IsNearSeekTarget())
		{
			bool hasMoreSeekTargets = _seekOffsets.Count > 1;
			if (hasMoreSeekTargets)
			{
				_seekOffsets.Dequeue();
			}
			else
			{
				_seekOffsets.Clear();
				Charge();
			}
		}
	}

	private void TickChargeState()
	{
		if (IsNearChargeTarget())
			_currentState = RammerStates.SEEKING;
	}

	private void Charge()
	{
		_currentState = RammerStates.CHARGING;

		Vector3 targetVelocity = (Owner.Target as CharacterBody3D).Velocity;
		float chargeSpeed = MovementConfig.MaxSpeedForward * MovementConfig.BoostSpeedMult;

		Vector3 predicted = Owner.Target.GlobalPosition;
		for (int i = 0; i < 3; i++)
		{
			float timeToIntercept = Owner.GlobalPosition.DistanceTo(predicted) / chargeSpeed;
			predicted = Owner.Target.GlobalPosition + (targetVelocity * timeToIntercept);
		}

		Vector3 toPredicted = predicted - Owner.GlobalPosition;
		toPredicted.Y = 0;
		ChargePosition = Owner.GlobalPosition + (toPredicted.Normalized() * (toPredicted.Length() + ChargeOvershoot));

		_chargeTimer.Start();
	}

	private void PickNewSeekTarget()
	{
		_seekOffsets.Clear();
		float distance = (float)GD.RandRange(MinFollowRange, MaxFollowRange);
		float angle = (float)GD.RandRange(-AttackFromFrontAngleRange, AttackFromFrontAngleRange);

		Vector2 final = Vector2.Up.Rotated(angle) * distance;
		Vector2 arrivalDirection = -final.Normalized();

		_seekOffsets.Enqueue(final - (arrivalDirection * ApproachDistance));
		_seekOffsets.Enqueue(final);
		seekPickedAtMsec = Time.GetTicksMsec();
	}

	private bool IsNearSeekTarget()
	{
		return Owner.GlobalPosition.DistanceTo(CurrentSeekPosition) < SeekReachedSensitivity;
	}
	private bool IsNearChargeTarget()
	{
		return Owner.GlobalPosition.DistanceTo(ChargePosition) < ChargeReachedSensitivity;
	}

	private void CalculateSeekMovement(out MovementInfo movementInfo)
	{
		movementInfo = new MovementInfo()
		{
			Direction = CalculateSeekDirection(CurrentSeekPosition),
			LimitSpeedFactor = CalculateSpeedLimitFactor(),
			WantsJump = false,
			WantsBoost = false
		};
	}

	private void CalculateChargeMovement(out MovementInfo movementInfo)
	{
		movementInfo = new MovementInfo()
		{
			Direction = CalculateSeekDirection(ChargePosition),
			LimitSpeedFactor = 1.0f,
			WantsJump = false,
			WantsBoost = true
		};
	}

	private Vector2 CalculateSeekDirection(Vector3 targetPosition)
	{
		Vector3 directionToSeekPosition = FlatOffsetToSeekPosition(targetPosition);
		Vector2 seekDirection;

		bool targetIsBehind = Owner.GlobalBasis.Z.Dot(directionToSeekPosition) > 0;
		if (targetIsBehind)
		{
			seekDirection = new Vector2(Mathf.Sign(Owner.GlobalBasis.X.Dot(directionToSeekPosition)), 1.0f);
		}
		else
		{
			seekDirection = new Vector2(
				Owner.GlobalBasis.X.Dot(directionToSeekPosition),
				1
			);
		}

		return seekDirection;
	}

	private float CalculateSpeedLimitFactor()
	{
		if (SlowdownRadius <= 0)
			return 1f;

		float distanceAhead = Owner.GlobalPosition.DistanceTo(CurrentSeekPosition);
		if (distanceAhead >= SlowdownRadius)
			return 1f;

		return Mathf.Clamp(distanceAhead / SlowdownRadius, SpeedSlowdownMinRatio, 1f);
	}

	private Vector3 FlatOffsetToSeekPosition(Vector3 targetPosition)
	{
		Vector3 offset = targetPosition - Owner.GlobalPosition;
		offset.Y = 0;

		if (offset != Vector3.Zero)
			offset = offset.Normalized();

		return offset;
	}

	private void DebugDrawGizmos()
	{
		Vector3 targetPos = Owner.Target.GlobalPosition;

		VectorRenderer.DrawBand(targetPos, MinFollowRange, MaxFollowRange, Colors.Green, dashed: true);

		switch (_currentState)
		{
			case RammerStates.SEEKING:
				VectorRenderer.DrawDisc(CurrentSeekPosition, SeekReachedSensitivity, _seekOffsets.Count > 1 ? Colors.Green : Colors.Orange);
				break;
			case RammerStates.CHARGING:
				VectorRenderer.DrawDisc(ChargePosition, ChargeReachedSensitivity, Colors.Red);
				break;
			default:
				break;
		}
	}
}
