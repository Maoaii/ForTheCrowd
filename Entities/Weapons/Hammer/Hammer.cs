using CarGame.Entities.Components.AimingSystem;
using CarGame.Entities.Player.Weapons;
using CarGame.Systems.Blackboards;
using CarGame.Utils.Debug;
using Godot;

public partial class Hammer : Area3D, IDamageProvider, IWeapon
{
	[Export] public Marker3D ImpactPoint;

	public BlackboardComponent Blackboard { get; private set; }
	public HammerWeaponConfig WeaponConfig { get; private set; }

	private bool _isEnabled = true;
	private bool _isSlamming;
	private Timer _cooldownTimer;
	private Tween _slamTween;
	private float _targetYaw;
	private ulong _lastTargetFrame;

	public override void _Ready()
	{
		base._Ready();

		if (WeaponConfig == null)
		{
			GD.PushWarning("WeaponConfig is missing or not a HammerWeaponConfig. Was Setup called?");
			return;
		}

		CollisionMask = WeaponConfig.CollisionMask;
		CollisionLayer = WeaponConfig.CollisionLayer;
		Monitorable = false;

		_cooldownTimer = new Timer()
		{
			WaitTime = WeaponConfig.Cooldown,
			Autostart = false,
			OneShot = true,
		};

		AddChild(_cooldownTimer);
	}

	public override void _Process(double delta)
	{
		base._Process(delta);
		if (WeaponConfig == null)
			return;

		UpdateYaw((float)delta);
		VectorRenderer.DrawCircle(GlobalPosition, WeaponConfig.AttackRange, Colors.Blue);
	}

	public void Setup(WeaponConfig config, BlackboardComponent blackboard, bool enabled, WeaponSlot weaponMount)
	{
		WeaponConfig = config as HammerWeaponConfig;
		Blackboard = blackboard;
		_isEnabled = enabled;
	}

	public bool TryGetDamage(out DamageInfo damageInfo)
	{
		damageInfo = default;
		if (!_isEnabled || !_isSlamming)
			return false;

		damageInfo = new DamageInfo(Amount: WeaponConfig.Damage);
		return true;
	}

	public bool TryActivate(TargetInfo targetInfo)
	{
		if (WeaponConfig == null || !_isEnabled)
			return false;

		Vector3 toTarget = targetInfo.Position - GlobalPosition;
		toTarget.Y = 0.0f;
		if (toTarget.Length() > WeaponConfig.AttackRange)
			return false;

		_targetYaw = GetYawTowards(targetInfo.Position);
		_lastTargetFrame = Engine.GetPhysicsFrames();

		if (!_cooldownTimer.IsStopped())
			return false;

		_cooldownTimer.Start();
		SlamAnimation();

		return true;
	}

	private void UpdateYaw(float delta)
	{
		// Lock the direction while the head is down so the impact stays where it landed.
		if (_isSlamming)
			return;

		// TryActivate isn't called when there is no target, or bails when it's out of range.
		bool hasTarget = Engine.GetPhysicsFrames() - _lastTargetFrame <= 1;
		float desiredYaw = hasTarget || !WeaponConfig.ReturnToForwardWithoutTarget ? _targetYaw : 0.0f;

		float weight = 1.0f - Mathf.Exp(-WeaponConfig.TurnSmoothing * delta);
		Rotation = new Vector3(Rotation.X, Mathf.LerpAngle(Rotation.Y, desiredYaw, weight), Rotation.Z);
	}

	// Yaw in the parent slot's space, so Rotation.Y faces the target.
	private float GetYawTowards(Vector3 globalTarget)
	{
		if (GetParent() is not Node3D parent)
			return 0.0f;

		Vector3 local = parent.ToLocal(globalTarget) - Position;
		local.Y = 0.0f;
		if (local.LengthSquared() < 0.0001f)
			return Rotation.Y;

		return Vector3.Forward.SignedAngleTo(local, Vector3.Up);
	}

	private void SlamAnimation()
	{
		_slamTween?.Kill();
		SetHitActive(false);

		float windUp = Mathf.DegToRad(WeaponConfig.WindUpAngle);
		float slam = -Mathf.DegToRad(WeaponConfig.SlamAngle);
		float bounce = Mathf.DegToRad(WeaponConfig.ImpactBounceAngle);

		_slamTween = CreateTween();

		// Wind up
		_slamTween.TweenProperty(this, "rotation:x", windUp, WeaponConfig.WindUpTime)
			.SetTrans(Tween.TransitionType.Sine)
			.SetEase(Tween.EaseType.Out);

		// Slam
		_slamTween.TweenCallback(Callable.From(() => SetHitActive(true)));
		_slamTween.TweenProperty(this, "rotation:x", slam, WeaponConfig.SlamTime)
			.SetTrans(Tween.TransitionType.Expo)
			.SetEase(Tween.EaseType.In);

		// Impact
		_slamTween.TweenCallback(Callable.From(SpawnImpact));
		_slamTween.TweenProperty(this, "rotation:x", slam + bounce, WeaponConfig.ImpactHoldTime * 0.4f)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.Out);
		_slamTween.TweenProperty(this, "rotation:x", slam, WeaponConfig.ImpactHoldTime * 0.6f)
			.SetTrans(Tween.TransitionType.Bounce)
			.SetEase(Tween.EaseType.Out);
		_slamTween.TweenCallback(Callable.From(() => SetHitActive(false)));

		// Recover
		_slamTween.TweenProperty(this, "rotation:x", 0.0f, WeaponConfig.RecoverTime)
			.SetTrans(Tween.TransitionType.Sine)
			.SetEase(Tween.EaseType.InOut);
	}

	private void SpawnImpact()
	{
		if (WeaponConfig.ImpactScene == null)
			return;

		Node3D impact = WeaponConfig.ImpactScene.Instantiate<Node3D>();
		impact.Position = ImpactPoint != null ? ImpactPoint.GlobalPosition : GlobalPosition;
		GetTree().Root.CallDeferred(Node.MethodName.AddChild, impact);
	}

	private void SetHitActive(bool active)
	{
		_isSlamming = active;
		SetDeferred(Area3D.PropertyName.Monitorable, active);
	}
}
