using System;
using CarGame.Entities.Components.AimingSystem;
using Godot;

namespace CarGame.Entities.Player.Weapons;

[Tool]
[GlobalClass]
public partial class PlayerWeaponManager : WeaponManager
{
	private int currentlySelectedWeaponSlot = 0;

	public override void _Ready()
	{
		base._Ready();
		for (int i = 0; i < WeaponConfigs.Count; i++)
			_slots[i].Equip(WeaponConfigs[i], Blackboard);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (Engine.IsEditorHint())
			return;

		base._PhysicsProcess(delta);

		if (Blackboard.Input.WantsToggleSelectedWeapon)
			ToggleSelectedWeapon();
	}

	public void FireWeapon()
	{
		WeaponSlot weaponSlot = _slots[currentlySelectedWeaponSlot];

		AimingProvider.TryGetTarget(weaponSlot, out TargetInfo target);
		weaponSlot.TryActivate(target, Blackboard.Kinematics.Velocity);
	}

	public void ToggleSelectedWeapon()
	{
		currentlySelectedWeaponSlot = Mathf.PosMod(currentlySelectedWeaponSlot + 1, 2);
	}

	public void SetWeapon(int slot, WeaponConfig config)
	{
		if (Engine.IsEditorHint())
			return;
		if (slot < 0 || slot >= _slots.Count)
			throw new ArgumentOutOfRangeException(nameof(slot));

		_slots[slot].Equip(config, Blackboard);
	}
}
