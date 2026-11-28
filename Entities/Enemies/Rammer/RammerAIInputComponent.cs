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
	[Export(PropertyHint.Range, "0,50,0.1,suffix:m")] public float ChargeReachedSensitivity;
	[Export(PropertyHint.Range, "0,100,0.1,suffix:s")] public float ChargeTime;
	[Export(PropertyHint.Range, "0,20,0.1,suffix:m")] public float ChargeOvershoot;

	private Vector2 _currentSeekOffset = Vector2.Zero;
	private ulong seekPickedAtMsec;
	private RammerStates _currentState;
	private Timer _chargeTimer;

	public Vector3 SeekPosition => Owner.Target.GlobalPosition + new Vector3(_currentSeekOffset.X, 0, _currentSeekOffset.Y);
	public Vector3 ChargePosition;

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
		GD.Print(_currentState);
		switch (_currentState)
		{
			case RammerStates.SEEKING:
				UpdateSeekState();
				CalculateSeekMovement(out movementInfo);
				break;

			case RammerStates.CHARGING:
				UpdateChargeState();
				CalculateChargeMovement(out movementInfo);
				break;

			default:
				break;
		}
	}

	private void UpdateSeekState()
	{
		ulong now = Time.GetTicksMsec();
		bool hasSeekTarget = _currentSeekOffset != Vector2.Zero;
		bool expired = SeekMaxLifetime > 0 && now - seekPickedAtMsec >= SeekMaxLifetime;

		if (!hasSeekTarget || expired)
			PickNewSeekTarget();

		UpdateSeekTargetPosition();

		bool nearSeekTarget = hasSeekTarget && IsNearSeekTarget();
		if (nearSeekTarget)
			Charge();
	}

	private void UpdateChargeState()
	{
		if (IsNearChargeTarget())
			_currentState = RammerStates.SEEKING;
	}

	private void UpdateSeekTargetPosition()
	{
		// TODO: need to keep the same angle and distance considering the front of the target
	}

	private void Charge()
	{
		_currentSeekOffset = Vector2.Zero;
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
		float distance = (float)GD.RandRange(MinFollowRange, MaxFollowRange);
		float angle = (float)GD.RandRange(-AttackFromFrontAngleRange, AttackFromFrontAngleRange);

		Vector2 flatFrontVector = new Vector2(-Owner.Target.GlobalBasis.Z.X, -Owner.Target.GlobalBasis.Z.Z);

		_currentSeekOffset = flatFrontVector.Rotated(angle) * distance;
		seekPickedAtMsec = Time.GetTicksMsec();
	}

	private bool IsNearSeekTarget()
	{
		return Owner.GlobalPosition.DistanceTo(SeekPosition) < SeekReachedSensitivity;
	}
	private bool IsNearChargeTarget()
	{
		return Owner.GlobalPosition.DistanceTo(ChargePosition) < ChargeReachedSensitivity;
	}

	private void CalculateSeekMovement(out MovementInfo movementInfo)
	{
		movementInfo = new MovementInfo()
		{
			Direction = CalculateSeekDirection(SeekPosition),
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

		float distanceAhead = Owner.GlobalPosition.DistanceTo(SeekPosition);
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
		VectorRenderer.DrawDisc(_currentState == RammerStates.SEEKING ? SeekPosition : ChargePosition, SlowdownRadius, Colors.OrangeRed);
		VectorRenderer.DrawDisc(_currentState == RammerStates.SEEKING ? SeekPosition : ChargePosition, _currentState == RammerStates.SEEKING ? SeekReachedSensitivity : ChargeReachedSensitivity, Colors.Red);
	}
}
