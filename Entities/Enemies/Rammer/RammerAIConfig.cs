using Godot;

namespace CarGame.Entities.Rammer;

[Tool]
[GlobalClass]
public partial class RammerAIConfig : Resource
{
	/// <summary>Closest distance from the target a seek point can be picked at, in meters.</summary>
	[ExportGroup("Seeking")]
	[Export(PropertyHint.Range, "0,200,1,suffix:m")] public float MinFollowRange { get; set; } = 61f;

	/// <summary>Farthest distance from the target a seek point can be picked at, in meters.</summary>
	[Export(PropertyHint.Range, "0,200,1,suffix:m")] public float MaxFollowRange { get; set; } = 77f;

	/// <summary>Distance at which a seek point counts as reached, in meters.</summary>
	[Export(PropertyHint.Range, "0,50,0.1,suffix:m")] public float SeekReachedSensitivity { get; set; } = 5f;

	/// <summary>Seconds before an unreached seek target is abandoned and a new one is picked. 0 = never.</summary>
	[Export(PropertyHint.Range, "0,60,0.1,suffix:s")] public float SeekMaxLifetime { get; set; } = 20f;

	/// <summary>Smallest angle from the target's front the rammer attacks from. Side is picked at random.</summary>
	[ExportGroup("Approach")]
	[Export(PropertyHint.Range, "0,90,0.1,radians_as_degrees")] public float MinAttackAngle { get; set; } = Mathf.DegToRad(35f);

	/// <summary>Largest angle from the target's front the rammer attacks from.</summary>
	[Export(PropertyHint.Range, "0,90,0.1,radians_as_degrees")] public float MaxAttackAngle { get; set; } = Mathf.DegToRad(55f);

	/// <summary>How far beyond the final seek point the approach waypoint sits. Should be a few turning radii.</summary>
	[Export(PropertyHint.Range, "0,100,1,suffix:m")] public float ApproachDistance { get; set; } = 61f;

	/// <summary>A waypoint within this distance that is already behind the rammer counts as passed.</summary>
	[Export(PropertyHint.Range, "0,100,0.1,suffix:m")] public float WaypointPassRadius { get; set; } = 20f;

	/// <summary>Multiplies the lateral error into steering input. Higher = sharper corrections, more weaving.</summary>
	[ExportGroup("Steering")]
	[Export(PropertyHint.Range, "0,10,0.1")] public float SteeringGain { get; set; } = 3f;

	/// <summary>Speed limit ratio when the target is 90° or more off the heading. Keep below the drift threshold.</summary>
	[Export(PropertyHint.Range, "0,1,0.01")] public float CorneringSpeedRatio { get; set; } = 0.34f;

	/// <summary>Maximum distance to the predicted target position at which a charge can start, in meters.</summary>
	[ExportGroup("Line Up")]
	[Export(PropertyHint.Range, "0,200,1,suffix:m")] public float ChargeTriggerRange { get; set; } = 90f;

	/// <summary>Maximum angle between the heading and the predicted target position for a charge to start.</summary>
	[Export(PropertyHint.Range, "0,90,0.1,radians_as_degrees")] public float ChargeConeAngle { get; set; } = Mathf.DegToRad(15f);

	/// <summary>Lining up is abandoned if the target gets closer than this, in meters.</summary>
	[Export(PropertyHint.Range, "0,100,0.1,suffix:m")] public float LineUpMinDistance { get; set; } = 20f;

	/// <summary>Seconds of lining up before giving up and seeking again.</summary>
	[Export(PropertyHint.Range, "0,10,0.1,suffix:s")] public float LineUpMaxTime { get; set; } = 2f;

	/// <summary>Maximum duration of a charge, in seconds.</summary>
	[ExportGroup("Charge")]
	[Export(PropertyHint.Range, "0,20,0.1,suffix:s")] public float ChargeTime { get; set; } = 5f;

	/// <summary>How far past the predicted target position the charge keeps going, in meters.</summary>
	[Export(PropertyHint.Range, "0,50,0.1,suffix:m")] public float ChargeOvershoot { get; set; } = 10f;
}
