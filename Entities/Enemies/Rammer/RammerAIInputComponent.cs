using System.Collections.Generic;
using CarGame.Entities.Player;
using CarGame.Systems.Blackboards;
using CarGame.Utils.Debug;
using Godot;

namespace CarGame.Entities.Rammer;

[GlobalClass]
public partial class RammerAIInputComponent : Node
{
	private readonly record struct MovementInfo(Vector2 Direction, float LimitSpeedFactor, bool WantsJump, bool WantsBoost);
	private enum RammerStates
	{
		SEEKING,
		LINING_UP,
		CHARGING
	}

	[Export] public BlackboardComponent Blackboard;
	[Export] public EnemyBase Owner;
	[Export] public MovementConfig MovementConfig;
	[Export] public RammerAIConfig Config;

	private const float CorneringFullSlowdownAngle = Mathf.Pi / 2;

	private readonly Queue<Vector2> _seekOffsets = new();
	private ulong seekPickedAtMsec;
	private ulong _lineUpStartedAtMsec;
	private RammerStates _currentState;
	private Timer _chargeTimer;

	public Vector3 CurrentSeekPosition => ToWorld(_seekOffsets.Peek());
	public Vector3 ChargePosition;

	private Vector3 ToWorld(Vector2 offset) => Owner.Target.GlobalPosition + new Vector3(offset.X, 0, offset.Y).Rotated(Vector3.Up, Owner.Target.GlobalRotation.Y);

	private Vector3 Heading
	{
		get
		{
			Vector3 heading = Blackboard.Kinematics.MovementDirection;
			if (heading == Vector3.Zero)
				heading = -Owner.GlobalBasis.Z;
			heading.Y = 0;
			return heading.Normalized();
		}
	}

	public override void _Ready()
	{
		base._Ready();
		SetupChargeTimer();
	}

	private void SetupChargeTimer()
	{
		_chargeTimer = new Timer()
		{
			Autostart = false,
			OneShot = true,
			WaitTime = Config.ChargeTime
		};
		AddChild(_chargeTimer);
		_chargeTimer.Owner = this;
		_chargeTimer.Timeout += EnterSeek;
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
				break;
			case RammerStates.LINING_UP:
				TickLineUpState();
				break;
			case RammerStates.CHARGING:
				TickChargeState();
				break;
		}

		switch (_currentState)
		{
			case RammerStates.SEEKING:
				CalculateSeekMovement(out movementInfo);
				break;
			case RammerStates.LINING_UP:
				CalculateLineUpMovement(out movementInfo);
				break;
			case RammerStates.CHARGING:
				CalculateChargeMovement(out movementInfo);
				break;
		}
	}

	private void TickSeekState()
	{
		ulong now = Time.GetTicksMsec();
		bool hasSeekTarget = _seekOffsets.Count > 0;
		bool expired = Config.SeekMaxLifetime > 0 && (now - seekPickedAtMsec) / 1000f >= Config.SeekMaxLifetime;

		if (!hasSeekTarget || expired)
		{
			PickNewSeekTarget();
			return;
		}

		// TODO: might experiment with charging while seeking towards 1st seek point
		bool onFinalLeg = _seekOffsets.Count == 1;
		if (onFinalLeg && CanCharge())
		{
			Charge();
			return;
		}

		if (HasReachedOrPassed(CurrentSeekPosition))
		{
			if (onFinalLeg)
				EnterLineUp();
			else
				_seekOffsets.Dequeue();
		}
	}

	private void TickLineUpState()
	{
		if (CanCharge())
		{
			Charge();
			return;
		}

		Vector3 toTarget = Owner.Target.GlobalPosition - Owner.GlobalPosition;
		toTarget.Y = 0;
		bool tooClose = toTarget.Length() < Config.LineUpMinDistance;
		bool timedOut = (Time.GetTicksMsec() - _lineUpStartedAtMsec) / 1000f >= Config.LineUpMaxTime;
		if (tooClose || timedOut)
			EnterSeek();
	}

	private void TickChargeState()
	{
		bool passedChargePoint = Heading.Dot(FlatOffsetToSeekPosition(ChargePosition)) < 0;
		if (passedChargePoint)
			EnterSeek();
	}

	private void EnterSeek()
	{
		_chargeTimer.Stop();
		_currentState = RammerStates.SEEKING;
		PickNewSeekTarget();
	}

	private void EnterLineUp()
	{
		_seekOffsets.Clear();
		_currentState = RammerStates.LINING_UP;
		_lineUpStartedAtMsec = Time.GetTicksMsec();
	}

	private bool CanCharge()
	{
		Vector3 toPredicted = PredictTargetPosition() - Owner.GlobalPosition;
		toPredicted.Y = 0;
		return toPredicted.Length() <= Config.ChargeTriggerRange && Heading.AngleTo(toPredicted) <= Config.ChargeConeAngle;
	}

	private Vector3 PredictTargetPosition()
	{
		Vector3 targetVelocity = (Owner.Target as CharacterBody3D).Velocity;
		float chargeSpeed = MovementConfig.MaxSpeedForward * MovementConfig.BoostSpeedMult;

		Vector3 predicted = Owner.Target.GlobalPosition;
		for (int i = 0; i < 3; i++)
		{
			float timeToIntercept = Owner.GlobalPosition.DistanceTo(predicted) / chargeSpeed;
			predicted = Owner.Target.GlobalPosition + (targetVelocity * timeToIntercept);
		}

		return predicted;
	}

	private bool HasReachedOrPassed(Vector3 point)
	{
		float distance = Owner.GlobalPosition.DistanceTo(point);
		if (distance < Config.SeekReachedSensitivity)
			return true;

		bool isBehind = Heading.Dot(FlatOffsetToSeekPosition(point)) < 0;
		return distance < Config.WaypointPassRadius && isBehind;
	}

	private void Charge()
	{
		_seekOffsets.Clear();
		_currentState = RammerStates.CHARGING;

		Vector3 toPredicted = PredictTargetPosition() - Owner.GlobalPosition;
		toPredicted.Y = 0;
		ChargePosition = Owner.GlobalPosition + (toPredicted.Normalized() * (toPredicted.Length() + Config.ChargeOvershoot));

		_chargeTimer.Start();
	}

	private void PickNewSeekTarget()
	{
		_seekOffsets.Clear();
		float distance = (float)GD.RandRange(Config.MinFollowRange, Config.MaxFollowRange);
		float side = GD.Randf() < 0.5f ? -1f : 1f;
		float angle = side * (float)GD.RandRange(Config.MinAttackAngle, Config.MaxAttackAngle);

		Vector2 final = Vector2.Up.Rotated(angle) * distance;
		Vector2 arrivalDirection = -final.Normalized();

		_seekOffsets.Enqueue(final - (arrivalDirection * Config.ApproachDistance));
		_seekOffsets.Enqueue(final);
		seekPickedAtMsec = Time.GetTicksMsec();
	}

	private void CalculateSeekMovement(out MovementInfo movementInfo)
	{
		movementInfo = new MovementInfo()
		{
			Direction = CalculateSeekDirection(CurrentSeekPosition),
			LimitSpeedFactor = CalculateCorneringSpeedFactor(CurrentSeekPosition),
			WantsJump = false,
			WantsBoost = false
		};
	}

	private void CalculateLineUpMovement(out MovementInfo movementInfo)
	{
		Vector3 predicted = PredictTargetPosition();
		movementInfo = new MovementInfo()
		{
			Direction = CalculateSeekDirection(predicted),
			LimitSpeedFactor = CalculateCorneringSpeedFactor(predicted),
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

	// TODO: need to understand what this does better
	private Vector2 CalculateSeekDirection(Vector3 targetPosition)
	{
		Vector3 directionToSeekPosition = FlatOffsetToSeekPosition(targetPosition);
		Vector3 heading = Heading;
		float lateral = heading.Cross(Vector3.Up).Dot(directionToSeekPosition);

		bool targetIsBehind = heading.Dot(directionToSeekPosition) < 0;
		float steer = targetIsBehind
			? (lateral < 0 ? -1f : 1f)
			: Mathf.Clamp(lateral * Config.SteeringGain, -1f, 1f);

		return new Vector2(steer, 1f);
	}

	// TODO: need to understand what this does better
	private float CalculateCorneringSpeedFactor(Vector3 targetPosition)
	{
		float angleError = Heading.AngleTo(FlatOffsetToSeekPosition(targetPosition));
		float t = Mathf.Clamp(angleError / CorneringFullSlowdownAngle, 0f, 1f);
		return Mathf.Lerp(1f, Config.CorneringSpeedRatio, t);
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

		VectorRenderer.DrawBand(targetPos, Config.MinFollowRange, Config.MaxFollowRange, Colors.Green, dashed: true);

		switch (_currentState)
		{
			case RammerStates.SEEKING:
				if (_seekOffsets.Count == 0)
					break;
				VectorRenderer.DrawDisc(CurrentSeekPosition, Config.SeekReachedSensitivity, _seekOffsets.Count > 1 ? Colors.Green : Colors.Orange);
				break;
			case RammerStates.LINING_UP:
				VectorRenderer.DrawDisc(PredictTargetPosition(), Config.SeekReachedSensitivity, Colors.Yellow);
				break;
			case RammerStates.CHARGING:
				VectorRenderer.DrawDisc(ChargePosition, Config.SeekReachedSensitivity, Colors.Red);
				break;
			default:
				break;
		}
	}
}
