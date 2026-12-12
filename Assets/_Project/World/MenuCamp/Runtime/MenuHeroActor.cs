using System.Collections.Generic;
using UnityEngine;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// One hero at the menu camp (human, elf or orc look of the game's hero rig) driven by AC_HeroMenu:
    /// seated idles / talk / laugh / look around (MenuCampDirector picks them), stand up and turn to the camera
    /// when focused, standing idle (with a greeting on arrival), sit back down. The head turns towards
    /// <see cref="LookTarget"/> after the Animator (LateUpdate). A trigger capsule on this object receives taps.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuHeroActor : MonoBehaviour
    {
        public enum Pose
        {
            Seated,
            StandingUp,
            Standing,
            SittingDown,
        }

        // Animator state names of AC_HeroMenu (one state per clip, same names as the clips).
        public const string SitIdleA = "Sit_Idle_A";
        public const string SitIdleB = "Sit_Idle_B";
        public const string SitIdleC = "Sit_Idle_C";
        public const string SitTalk = "Sit_Talk";
        public const string SitTalkB = "Sit_Talk_B";
        public const string SitLaugh = "Sit_Laugh";
        public const string SitLookAround = "Sit_LookAround";
        public const string StandUp = "Stand_Up";
        public const string SitDown = "Sit_Down";
        public const string StandIdle = "Stand_Idle";
        public const string StandGreetA = "Stand_Greet_A";
        public const string StandGreetB = "Stand_Greet_B";
        public const string StandGreetC = "Stand_Greet_C";

        public static readonly string[] AllStates =
        {
            SitIdleA, SitIdleB, SitIdleC, SitTalk, SitTalkB, SitLaugh, SitLookAround, StandUp, SitDown, StandIdle, StandGreetA, StandGreetB, StandGreetC,
        };

        private static readonly string[] SeatedIdles = { SitIdleA, SitIdleB, SitIdleC };

        [SerializeField] private string raceId;
        [SerializeField] private int seat;
        [SerializeField] private Animator animator;
        [SerializeField, Tooltip("The model root that turns (yaw) when standing up; the hero object itself stays put.")]
        private Transform turnRoot;
        [SerializeField] private Transform head;
        [SerializeField, Tooltip("Greeting played once when the hero has stood up (Stand_Greet_A/B/C).")]
        private string greeting = StandGreetA;
        [SerializeField, Range(0f, 1f)] private float maxLookWeight = 0.65f;
        [SerializeField] private Color focusRim = new Color(0.91f, 0.71f, 0.30f, 0.55f);
        [SerializeField] private Color hoverRim = new Color(0.95f, 0.85f, 0.6f, 0.3f);

        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private readonly Dictionary<string, float> lengths = new Dictionary<string, float>();
        private Renderer[] renderers;
        private MaterialPropertyBlock block;
        private Vector3 headForwardLocal;
        private Quaternion lookOffset = Quaternion.identity;
        private float lookWeight;
        private bool rimApplied;
        private Color rimColour;

        private Pose pose = Pose.Seated;
        private bool wantStand;
        private string current;
        private float stateTime;
        private float seatedYaw;
        private float standYaw;
        private float idleUntil;
        private string oneShot;
        private System.Random random;

        public string RaceId => raceId;
        public int Seat => seat;
        public Pose CurrentPose => pose;
        public string CurrentState => current;
        public Animator Animator => animator;

        /// <summary>True while a seated one-shot (talk, laugh, look around) plays.</summary>
        public bool Busy => oneShot != null;

        public bool IsSeatedFree => pose == Pose.Seated && !wantStand;

        /// <summary>World point the head turns to (null: follow the animation).</summary>
        public Vector3? LookTarget { get; set; }

        public bool Hovered { get; set; }

        /// <summary>World point a standing hero turns to (the race select camera).</summary>
        public Vector3 FacePoint { get; set; }

        public void Configure(string race, int seatIndex, Animator anim, Transform turn, Transform headBone, string greet)
        {
            raceId = race;
            seat = seatIndex;
            animator = anim;
            turnRoot = turn;
            head = headBone;
            greeting = greet;
        }

        private void Awake()
        {
            random = new System.Random(1234 + seat * 97);
            renderers = GetComponentsInChildren<Renderer>(true);
            block = new MaterialPropertyBlock();
            if (turnRoot == null) turnRoot = transform;
            seatedYaw = turnRoot.localEulerAngles.y;
            if (head != null) headForwardLocal = Quaternion.Inverse(head.rotation) * transform.forward;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                foreach (var clip in animator.runtimeAnimatorController.animationClips)
                {
                    if (clip != null) lengths[clip.name] = clip.length;
                }
            }
        }

        private void OnEnable()
        {
            pose = Pose.Seated;
            wantStand = false;
            oneShot = null;
            Play(SeatedIdles[seat % SeatedIdles.Length], 0f, (float)random.NextDouble());
            idleUntil = Time.time + 6f + (float)random.NextDouble() * 6f;
        }

        public float Length(string state) => lengths.TryGetValue(state, out var l) ? l : 1f;

        /// <summary>Stand up (true) or sit down (false); safe to call every frame and mid-motion.</summary>
        public void SetStanding(bool stand) => wantStand = stand;

        /// <summary>A seated one-shot (talk, laugh, look around); ignored unless sitting and free.</summary>
        public bool PlaySeatedOneShot(string state)
        {
            if (!IsSeatedFree || animator == null) return false;
            oneShot = state;
            Play(state, 0.3f, 0f);
            return true;
        }

        private void Play(string state, float fade, float normalizedOffset)
        {
            current = state;
            stateTime = normalizedOffset * Length(state);
            if (animator == null || !animator.isActiveAndEnabled) return;
            animator.CrossFadeInFixedTime(state, fade, 0, stateTime);
        }

        private void Update()
        {
            var dt = Time.deltaTime;
            stateTime += dt;
            switch (pose)
            {
                case Pose.Seated:
                    if (wantStand)
                    {
                        oneShot = null;
                        BeginStand(0f);
                        break;
                    }

                    if (oneShot != null && stateTime >= Length(oneShot) - 0.3f)
                    {
                        oneShot = null;
                        Play(SeatedIdles[random.Next(SeatedIdles.Length)], 0.35f, (float)random.NextDouble() * 0.5f);
                        idleUntil = Time.time + 7f + (float)random.NextDouble() * 8f;
                    }
                    else if (oneShot == null && Time.time >= idleUntil)
                    {
                        // switch to another seated idle now and then (desynchronised shifting of weight)
                        Play(SeatedIdles[random.Next(SeatedIdles.Length)], 0.6f, (float)random.NextDouble());
                        idleUntil = Time.time + 7f + (float)random.NextDouble() * 8f;
                    }

                    break;
                case Pose.StandingUp:
                    if (!wantStand)
                    {
                        BeginSit(1f - Progress(StandUp));
                        break;
                    }

                    if (stateTime >= Length(StandUp))
                    {
                        pose = Pose.Standing;
                        if (!string.IsNullOrEmpty(greeting))
                        {
                            oneShot = greeting;
                            Play(greeting, 0.15f, 0f);
                        }
                        else
                        {
                            Play(StandIdle, 0.2f, 0f);
                        }
                    }

                    break;
                case Pose.Standing:
                    if (!wantStand)
                    {
                        oneShot = null;
                        BeginSit(0f);
                        break;
                    }

                    if (oneShot != null && stateTime >= Length(oneShot) - 0.25f)
                    {
                        oneShot = null;
                        Play(StandIdle, 0.25f, 0f);
                    }

                    break;
                case Pose.SittingDown:
                    if (wantStand)
                    {
                        BeginStand(1f - Progress(SitDown));
                        break;
                    }

                    if (stateTime >= Length(SitDown))
                    {
                        pose = Pose.Seated;
                        Play(SeatedIdles[random.Next(SeatedIdles.Length)], 0.3f, 0f);
                        idleUntil = Time.time + 6f + (float)random.NextDouble() * 6f;
                    }

                    break;
            }

            UpdateYaw();
            UpdateRim(dt);
        }

        private float Progress(string state) => Mathf.Clamp01(stateTime / Mathf.Max(Length(state), 0.01f));

        private void BeginStand(float progress)
        {
            pose = Pose.StandingUp;
            standYaw = YawTowards(FacePoint);
            Play(StandUp, progress > 0f ? 0.1f : 0.2f, progress);
        }

        private void BeginSit(float progress)
        {
            pose = Pose.SittingDown;
            Play(SitDown, progress > 0f ? 0.1f : 0.2f, progress);
        }

        private float YawTowards(Vector3 worldPoint)
        {
            var parent = turnRoot.parent != null ? turnRoot.parent : transform;
            var local = parent.InverseTransformPoint(worldPoint) - turnRoot.localPosition;
            local.y = 0f;
            if (local.sqrMagnitude < 0.0001f) return seatedYaw;
            var yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            // turn the short way, but never more than 120 degrees from the seat (stays readable)
            var delta = Mathf.Clamp(Mathf.DeltaAngle(seatedYaw, yaw), -120f, 120f);
            return seatedYaw + delta;
        }

        /// <summary>The body turns while the hips are above the feet: late in Stand_Up, early in Sit_Down.</summary>
        private void UpdateYaw()
        {
            float turn;
            switch (pose)
            {
                case Pose.StandingUp:
                    turn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, Progress(StandUp)));
                    break;
                case Pose.Standing:
                    standYaw = Mathf.MoveTowardsAngle(standYaw, YawTowards(FacePoint), 90f * Time.deltaTime);
                    turn = 1f;
                    break;
                case Pose.SittingDown:
                    turn = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.55f, Progress(SitDown)));
                    break;
                default:
                    turn = 0f;
                    break;
            }

            var e = turnRoot.localEulerAngles;
            e.y = Mathf.LerpAngle(seatedYaw, standYaw, turn);
            turnRoot.localEulerAngles = e;
        }

        private void UpdateRim(float dt)
        {
            var focus = pose == Pose.Standing || pose == Pose.StandingUp;
            var target = focus ? focusRim : Hovered ? hoverRim : new Color(hoverRim.r, hoverRim.g, hoverRim.b, 0f);
            var next = Color.Lerp(rimColour, target, 1f - Mathf.Exp(-6f * dt));
            if (rimApplied && Mathf.Abs(next.a - rimColour.a) < 0.0005f && Mathf.Abs(next.a - target.a) < 0.0005f) return;
            rimColour = next;
            rimApplied = true;
            block.SetColor(RimColorId, rimColour);
            foreach (var r in renderers)
            {
                if (r != null) r.SetPropertyBlock(block);
            }
        }

        private void LateUpdate()
        {
            if (head == null) return;
            var wantWeight = LookTarget.HasValue && current != SitLookAround && current != SitLaugh ? maxLookWeight : 0f;
            if (pose == Pose.StandingUp || pose == Pose.SittingDown) wantWeight *= 0.4f;
            lookWeight = Mathf.MoveTowards(lookWeight, wantWeight, Time.deltaTime * 1.6f);
            if (lookWeight <= 0.001f) return;

            var animatedForward = head.rotation * headForwardLocal;
            var target = LookTarget ?? head.position + animatedForward;
            var dir = target - head.position;
            if (dir.sqrMagnitude < 0.0001f) return;

            // clamp relative to the body's facing: yaw +-55, pitch +-25 degrees
            var body = turnRoot.rotation;
            var local = Quaternion.Inverse(body) * dir.normalized;
            var yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -55f, 55f);
            var pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg, -25f, 25f);
            var clamped = body * (Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward);

            var wanted = Quaternion.FromToRotation(animatedForward, clamped);
            lookOffset = Quaternion.Slerp(lookOffset, wanted, 1f - Mathf.Exp(-8f * Time.deltaTime));
            head.rotation = Quaternion.Slerp(Quaternion.identity, lookOffset, lookWeight) * head.rotation;
        }
    }
}
