using UnityEngine;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// Keeps the seated heroes lively and out of step: a slow conversation (one speaker talks with gestures,
    /// the others turn their heads to the speaker), a laugh now and then after a line, an occasional look
    /// around. The standing (focused) hero is left out; deterministic random for repeatable screenshots.
    /// </summary>
    public sealed class MenuCampDirector : MonoBehaviour
    {
        [SerializeField] private MenuHeroActor[] heroes = new MenuHeroActor[0];
        [SerializeField] private Transform fire;
        [SerializeField, Tooltip("Seconds between the end of one line and the next speaker.")]
        private Vector2 pause = new Vector2(1.2f, 3.5f);
        [SerializeField, Range(0f, 1f)] private float laughChance = 0.35f;
        [SerializeField, Range(0f, 1f)] private float lookAroundChance = 0.2f;

        private System.Random random = new System.Random(7);
        private MenuHeroActor speaker;
        private float nextLine;
        private float lineEnds;
        private float laughAt = -1f;
        private MenuHeroActor laugher;

        public MenuHeroActor Speaker => speaker;

        public void Configure(MenuHeroActor[] actors, Transform fireTransform)
        {
            heroes = actors;
            fire = fireTransform;
        }

        private void OnEnable()
        {
            random = new System.Random(7);
            speaker = null;
            nextLine = Time.time + 1.0f;
            laughAt = -1f;
        }

        private void Update()
        {
            var now = Time.time;
            if (speaker != null && (now >= lineEnds || !speaker.Busy))
            {
                if (now >= lineEnds - 0.05f && random.NextDouble() < laughChance)
                {
                    laugher = Pick(speaker);
                    laughAt = now + 0.15f + (float)random.NextDouble() * 0.4f;
                }

                speaker = null;
                nextLine = now + Mathf.Lerp(pause.x, pause.y, (float)random.NextDouble());
            }

            if (laughAt >= 0f && now >= laughAt)
            {
                laughAt = -1f;
                laugher?.PlaySeatedOneShot(MenuHeroActor.SitLaugh);
                laugher = null;
            }

            if (speaker == null && now >= nextLine)
            {
                var who = Pick(null);
                if (who != null)
                {
                    if (random.NextDouble() < lookAroundChance)
                    {
                        who.PlaySeatedOneShot(MenuHeroActor.SitLookAround);
                        nextLine = now + 2.5f + (float)random.NextDouble() * 2f;
                    }
                    else
                    {
                        var line = random.NextDouble() < 0.5 ? MenuHeroActor.SitTalk : MenuHeroActor.SitTalkB;
                        if (who.PlaySeatedOneShot(line))
                        {
                            speaker = who;
                            lineEnds = now + who.Length(line) - 0.3f;
                        }
                        else
                        {
                            nextLine = now + 1f;
                        }
                    }
                }
                else
                {
                    nextLine = now + 1f;
                }
            }

            UpdateLooks();
        }

        /// <summary>Listeners look at the speaker; the speaker looks between the listeners; with no speaker, at the fire.</summary>
        private void UpdateLooks()
        {
            foreach (var h in heroes)
            {
                if (h == null) continue;
                if (h.CurrentPose == MenuHeroActor.Pose.Standing || h.CurrentPose == MenuHeroActor.Pose.StandingUp)
                {
                    h.LookTarget = h.FacePoint;
                    continue;
                }

                if (speaker != null && speaker != h)
                {
                    h.LookTarget = HeadPoint(speaker);
                }
                else if (speaker == h)
                {
                    h.LookTarget = ListenersCentre(h);
                }
                else
                {
                    h.LookTarget = fire != null ? fire.position + Vector3.up * 0.1f : (Vector3?)null;
                }
            }
        }

        private static Vector3 HeadPoint(MenuHeroActor h) => h.transform.position + Vector3.up * 0.95f - h.transform.forward * 0.2f;

        private Vector3? ListenersCentre(MenuHeroActor self)
        {
            var sum = Vector3.zero;
            var n = 0;
            foreach (var h in heroes)
            {
                if (h == null || h == self) continue;
                sum += HeadPoint(h);
                n++;
            }

            return n > 0 ? sum / n : (Vector3?)null;
        }

        private MenuHeroActor Pick(MenuHeroActor except)
        {
            var count = 0;
            foreach (var h in heroes)
            {
                if (h != null && h != except && h.IsSeatedFree && !h.Busy) count++;
            }

            if (count == 0) return null;
            var k = random.Next(count);
            foreach (var h in heroes)
            {
                if (h == null || h == except || !h.IsSeatedFree || h.Busy) continue;
                if (k-- == 0) return h;
            }

            return null;
        }
    }
}
