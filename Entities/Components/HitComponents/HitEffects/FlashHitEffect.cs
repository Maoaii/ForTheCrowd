using System;
using System.Linq;
using Godot;

[GlobalClass]
public partial class FlashHitEffect : HitEffect
{
	[Export] private MeshInstance3D _mesh;
	[Export(PropertyHint.Range, "0,1,0.01,suffix:s")] private float FlashHitTime;

	private HealthComponent healthComponent;

	public override void _Ready()
	{
		base._Ready();

		healthComponent = GetParent<HealthComponent>();
		healthComponent.HealthChanged += (oldHealth, newHealth) => ApplyOnHitEffect();
	}

	public override void ApplyOnHitEffect()
	{
		Material meshMaterial = _mesh.Mesh.SurfaceGetMaterial(0);
		Color originalMeshAlbedo = (meshMaterial as StandardMaterial3D).AlbedoColor;
		if (meshMaterial is StandardMaterial3D)
			(meshMaterial as StandardMaterial3D).AlbedoColor = Colors.White;

		GetTree().CreateTimer(FlashHitTime).Timeout += () => (meshMaterial as StandardMaterial3D).AlbedoColor = originalMeshAlbedo;
	}
}
