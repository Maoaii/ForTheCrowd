using System;
using Godot;

namespace CarGame.Entities.Player.Weapons;

[Tool]
[GlobalClass]
public partial class MowerWeaponConfig : WeaponConfig
{
	[Export] public float MinSpeed;
	[Export] public int Damage;
	[Export(PropertyHint.Layers3DPhysics)] public uint CollisionLayer { get; set; }
	[Export(PropertyHint.Layers3DPhysics)] public uint CollisionMask { get; set; }

}
