using Godot;

namespace CarGame.Entities.Player.Weapons;

[Tool]
[GlobalClass]
public partial class HammerWeaponConfig : WeaponConfig
{
	[Export] public float AttackRange;
	[Export] public int Damage;
	[Export] public float Cooldown;
	[Export(PropertyHint.Layers3DPhysics)] public uint CollisionLayer { get; set; }
	[Export(PropertyHint.Layers3DPhysics)] public uint CollisionMask { get; set; }

	// Spawned at the hammer's ImpactPoint when the slam hits the ground (e.g. a damaging Area3D like BarrelExplosion).
	[Export] public PackedScene ImpactScene;

	[ExportGroup("Animation")]
	[Export] public float TurnSmoothing = 12.0f;
	[Export] public bool ReturnToForwardWithoutTarget = true;
	[Export(PropertyHint.Range, "0,90,1,degrees")] public float WindUpAngle = 25.0f;
	[Export(PropertyHint.Range, "0,180,1,degrees")] public float SlamAngle = 100.0f;
	[Export(PropertyHint.Range, "0,30,0.5,degrees")] public float ImpactBounceAngle = 6.0f;
	[Export] public float WindUpTime = 0.15f;
	[Export] public float SlamTime = 0.12f;
	[Export] public float ImpactHoldTime = 0.15f;
	[Export] public float RecoverTime = 0.35f;
}
