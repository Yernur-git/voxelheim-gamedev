using UnityEngine;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// Fixed layout of the main menu camp (camp-local metres, the campfire at the origin, the camera to the south
    /// looking north). Shared by the runtime, MenuCampBuilder and Tools/Blender/world_menucamp.py (same numbers).
    /// </summary>
    public static class MenuCampLayout
    {
        public const string SceneName = "MenuCamp";
        public const string ScenePath = "Assets/_Project/Scenes/MenuCamp.unity";

        public const string HumanId = "race.human";
        public const string ElfId = "race.elf";
        public const string OrcId = "race.orc";

        /// <summary>Race IDs in seat order (left to right as seen by the camera).</summary>
        public static readonly string[] RaceIds = { HumanId, ElfId, OrcId };

        /// <summary>Seat angles around the fire in degrees (from +Z towards +X), same order as <see cref="RaceIds"/>.</summary>
        public static readonly float[] SeatAngles = { -60f, 0f, 60f };

        public const float HeroRadius = 1.3f;
        public const float LogBack = 0.30f;
        public const float SeatTop = 0.277f;

        /// <summary>The camp sits far away from the game world (which ends at about 1 km from the origin).</summary>
        public static readonly Vector3 CampOrigin = new Vector3(-2000f, 0f, -2000f);

        public static readonly Vector3 FirePosition = new Vector3(0f, 0.45f, 0f);

        /// <summary>Hero feet position (camp-local) for a seat index.</summary>
        public static Vector3 HeroPosition(int seat)
        {
            var a = SeatAngles[seat] * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * HeroRadius, 0f, Mathf.Cos(a) * HeroRadius);
        }

        /// <summary>
        /// Seated heroes face a point a little in front of the fire, on the camera side ("cheating" to the camera, as on
        /// a stage): the side heroes turn ~26 degrees towards the viewer, so their faces read in 3/4 instead of profile.
        /// </summary>
        public static readonly Vector3 SeatFacingPoint = new Vector3(0f, 0f, -1.0f);

        /// <summary>Yaw (degrees) of a hero sitting at <paramref name="seat"/>, turned to the fire and a bit to the camera.</summary>
        public static float SeatedYaw(int seat)
        {
            var d = SeatFacingPoint - HeroPosition(seat);
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        public static int SeatOf(string raceId)
        {
            for (var i = 0; i < RaceIds.Length; i++)
            {
                if (RaceIds[i] == raceId) return i;
            }

            return -1;
        }

        public static bool IsKnownRace(string raceId) => SeatOf(raceId) >= 0;

        // ------------------------------------------------------------------ camera shots (camp-local)

        /// <summary>Title: wide, the camp slightly right of the centre (the menu sits on the left).</summary>
        public static readonly CameraPose Title = new CameraPose(new Vector3(0.6f, 1.75f, -5.2f), new Vector3(-1.05f, 0.95f, 0.9f), 40f);

        /// <summary>Race select: closer and centred on the three heroes.</summary>
        public static readonly CameraPose RaceSelect = new CameraPose(new Vector3(0f, 1.3f, -3.45f), new Vector3(0f, 0.85f, 0.75f), 44f);

        /// <summary>Shift of the race select shot towards the focused hero (share of the hero's x).</summary>
        public const float FocusFollowLook = 0.32f;
        public const float FocusFollowPosition = 0.16f;

        public const float ShotBlendSeconds = 1.3f;
        public const float FocusBlendSeconds = 0.85f;
        public const float StartTransitionSeconds = 1.2f;

        /// <summary>Slow cinematic drift of the title shot: yaw amplitude (degrees) around the fire and period (s).</summary>
        public const float TitleOrbitDegrees = 7f;
        public const float TitleOrbitPeriod = 42f;
    }

    /// <summary>A camera position, look-at point and vertical field of view.</summary>
    public readonly struct CameraPose
    {
        public readonly Vector3 Position;
        public readonly Vector3 LookAt;
        public readonly float Fov;

        public CameraPose(Vector3 position, Vector3 lookAt, float fov)
        {
            Position = position;
            LookAt = lookAt;
            Fov = fov;
        }

        public static CameraPose Lerp(CameraPose a, CameraPose b, float t) =>
            new CameraPose(Vector3.LerpUnclamped(a.Position, b.Position, t), Vector3.LerpUnclamped(a.LookAt, b.LookAt, t), Mathf.LerpUnclamped(a.Fov, b.Fov, t));
    }
}
