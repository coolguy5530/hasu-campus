using System;
using System.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// Drives the living campus on stage 38 (docs/campus-roadmap.md M6): moves the non-player members along runtime
    /// NavMesh paths between their 4-slot school-day spots (CampusSchedule), simulates off-screen members virtually at
    /// walk speed so the minimap and streaming stay consistent, runs pairwise NPC-to-NPC meetings using real school
    /// story exchanges (CampusTalks.LoadPairExchange), and updates animation and cloth LOD by distance to the player.
    ///
    /// The members' chats play as the story plays their lines (#127): within the near LOD of you each is staged
    /// (TalkStaging.BeginChat: its lines' motions, expressions and commands on both, the one you overhear voiced), and
    /// its lines move on as the reader's auto mode moves on (LineSeconds). Before its first line the two close to the gap
    /// the story first stands them at (Approach, #164: composed, a row in docs/data-not-from-the-dump.md), so watching it
    /// through the story's cameras (TalkCamera.Watch) needn't slide one of them metres to her story place.
    /// </summary>
    public sealed class CampusLiving
    {
        public enum AgentState { Idle, Walking, Chatting }

        /// <summary>An overheard line from a nearby NPC-to-NPC exchange (for the subtle HUD chip and tests).</summary>
        public struct AmbientBubble
        {
            public int cidA;
            public int cidB;
            public string speakerJa;
            public string lineJa;
            public string lineEn;
            public float distance;
            public Vector3 worldPosition;
        }

        /// <summary>Virtual off-screen walking speed (m/s), matching Kaho's measured mot_00_40420@l walk loop.</summary>
        public const float VirtualWalkSpeed = 0.58f;
        /// <summary>Two spawned NPCs stop to chat when they come within this flat distance (m).</summary>
        public const float MeetingDistance = 2.6f;
        /// <summary>
        /// How long a line of an NPC-to-NPC exchange stays up (s) where its voice isn't in Local/voice, and every line's
        /// with boot.stageChats off (as before #127).
        /// </summary>
        public const float ChatLineSeconds = 3.2f;
        /// <summary>The reader's auto mode's wait after a line's voice (App.tsx autoPlayDelaySec), s.</summary>
        public const float AutoDelay = 0.8f;
        /// <summary>A chat's two close to its story's gap first where they stand farther apart than it by more than this (m).</summary>
        public const float GapSlack = 0.15f;
        /// <summary>The nearest the closing walk brings them (m: two bodies; the story has pairs 0.1 m apart, one behind the other).</summary>
        public const float MinGap = 0.5f;
        /// <summary>The longest the closing walk takes before the chat starts anyway, wherever she is (s: something in her way).</summary>
        public const float ApproachLimit = 4f;
        /// <summary>How long the closing walk goes on getting no nearer (5 cm) before the chat starts where she is (s).</summary>
        public const float StallLimit = 1f;
        /// <summary>Minimum cooldown between NPC-to-NPC chats for a member (s).</summary>
        public const float ChatCooldownSeconds = 45f;
        /// <summary>Maximum distance from the player to show an ambient overheard subtitle chip (m).</summary>
        public const float AmbientRange = 10f;
        /// <summary>LOD distance thresholds (m): Near keeps full cloth and 60 Hz face/helpers; Mid disables cloth and halves rate.</summary>
        public static float NearLodDistance => Application.isMobilePlatform ? 12f : 18f;
        public const float MidLodDistance = 35f;
        /// <summary>Half the width of the band round each LOD threshold (m) in which a member keeps her level.</summary>
        public const float LodBand = 1.5f;

        const float CornerReach = 0.65f;
        const float ArriveRadius = 0.75f;
        const float StuckInterval = 2.5f;
        const float StuckMinMove = 0.25f;

        readonly CampusBootstrap boot;
        readonly CampusNavMesh navMesh;
        readonly CampusSchedule schedule;
        readonly Func<Vector3, Vector3> openSpot;

        /// <summary>The nearest overheard NPC-to-NPC exchange within AmbientRange, or null when none is visible.</summary>
        public AmbientBubble? ActiveAmbient { get; private set; }

        public CampusLiving(CampusBootstrap boot, CampusNavMesh navMesh, CampusSchedule schedule, Func<Vector3, Vector3> openSpot)
        {
            this.boot = boot;
            this.navMesh = navMesh;
            this.schedule = schedule;
            this.openSpot = openSpot;
        }

        /// <summary>Assign current-slot goals to any slot that has not been planned yet.</summary>
        public void SyncNewSlots()
        {
            if (boot == null || schedule == null) return;
            var now = schedule.Slot;
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var s = boot.Slots[i];
                if (!s.hasAssignedSlot) AssignGoal(s, now);
            }
        }

        /// <summary>Recompute goals and NavMesh paths for every non-player member right away (e.g. after manual time change).</summary>
        public void ReplanAll()
        {
            if (boot == null || schedule == null) return;
            var now = schedule.Slot;
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var s = boot.Slots[i];
                if (s.agentState == AgentState.Chatting) EndPairChat(s, applyCooldown: false, resume: false);
                AssignGoal(s, now);
            }
            ActiveAmbient = null;
        }

        /// <summary>Cleanly cancel active pair chats and ambient subtitle when leaving stage 38 for a room.</summary>
        public void PauseForRoom()
        {
            if (boot == null) return;
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var s = boot.Slots[i];
                if (s.agentState == AgentState.Chatting) EndPairChat(s, applyCooldown: false);
            }
            ActiveAmbient = null;
        }

        /// <summary>
        /// How long line `i` of a chat stays up (s), as the reader's auto mode moves on (App.tsx): once its voice is over
        /// (its part of a shared recording), AutoDelay more, or none where the next line goes on in the same recording;
        /// and not before its last command has run (the line's durationSec, which the data doesn't carry, is at least
        /// that). Without its voice's file, ChatLineSeconds.
        /// </summary>
        public static float LineSeconds(CampusTalks.Talk t, int i)
        {
            var line = t.lines[i];
            float commands = line.cues.Values.SelectMany(c => c.events).Select(e => e.isLip ? e.at + e.sec : e.at).DefaultIfEmpty(0).Max();
            float clip = CampusVoice.Seconds(line.voice);
            if (clip < 0) return Mathf.Max(ChatLineSeconds, commands);
            float voice = Mathf.Max(0, (line.voiceEnd >= 0 ? Mathf.Min(line.voiceEnd, clip) : clip) - line.voiceStart);
            var next = i + 1 < t.lines.Count ? t.lines[i + 1] : null;
            bool goesOn = next != null && next.voice == line.voice && line.voiceEnd >= 0 && Mathf.Abs(next.voiceStart - line.voiceEnd) < 0.05f;
            return Mathf.Max(voice + (goesOn ? 0 : AutoDelay), commands);
        }

        float LineLength(CampusTalks.Talk t, int i) => boot.stageChats ? LineSeconds(t, i) : ChatLineSeconds;

        /// <summary>Called when a spawned member is freed past FarM.</summary>
        public void OnMemberFreed(CampusBootstrap.Slot s)
        {
            if (s != null && s.agentState == AgentState.Chatting) EndPairChat(s, applyCooldown: false);
        }

        /// <summary>Called when a slot is removed (e.g. player switches to walk as her).</summary>
        public void OnSlotRemoved(CampusBootstrap.Slot s)
        {
            if (s != null && s.agentState == AgentState.Chatting) EndPairChat(s, applyCooldown: false);
        }

        /// <summary>Immediately pause walking and cancel any NPC-to-NPC chat when the player talks to her.</summary>
        public void OnPlayerStartTalk(CampusBootstrap.Slot s)
        {
            if (s == null) return;
            if (s.agentState == AgentState.Chatting)
            {
                var partner = s.chatPartner;
                EndPairChat(s, applyCooldown: false);
                float brief = Time.time + 15f;
                s.chatCooldownUntil = Mathf.Max(s.chatCooldownUntil, brief);
                if (partner != null) partner.chatCooldownUntil = Mathf.Max(partner.chatCooldownUntil, brief);
            }
            if (s.member != null) s.member.wantSpeed = 0f;
            ActiveAmbient = null;
        }

        /// <summary>Resume her schedule after the player finishes talking to her.</summary>
        public void OnPlayerEndTalk(CampusBootstrap.Slot s)
        {
            if (s == null || !s.hasAssignedSlot) return;
            var pos = CurrentPosition(s);
            if (FlatDistance(pos, s.goal) > ArriveRadius) BuildPath(s, pos, s.goal);
            else s.agentState = AgentState.Idle;
        }

        /// <summary>Advance clock, pathing, virtual off-screen motion, pair meetings, LOD, and ambient subtitles.</summary>
        public void Tick(float dt)
        {
            if (boot == null || schedule == null || boot.Player == null) return;

            schedule.Advance(dt);
            var nowSlot = schedule.Slot;

            // 1. Ensure every slot is planned for the current time slot.
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var s = boot.Slots[i];
                if (!s.hasAssignedSlot || s.assignedSlot != nowSlot)
                {
                    if (s.agentState == AgentState.Chatting) EndPairChat(s, applyCooldown: false, resume: false);
                    AssignGoal(s, nowSlot);
                }
            }

            // 2. Keep the member the player is talking to stopped and facing the player.
            var talking = boot.Talking;
            if (talking != null)
            {
                if (talking.agentState == AgentState.Chatting) EndPairChat(talking, applyCooldown: false);
                if (talking.member != null)
                {
                    talking.member.wantSpeed = 0f;
                    var toPlayer = boot.Player.transform.position - talking.member.transform.position;
                    // (unless the story's cameras hold the talk: its turns are theirs, M13 TalkCamera)
                    if (boot.TalkCam == null || !boot.TalkCam.Holds) talking.member.wantYaw = Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg;
                    talking.spot = talking.member.transform.position;
                    talking.yaw = talking.member.transform.eulerAngles.y;
                }
            }

            // 3. Pairwise NPC-to-NPC meetings.
            UpdatePairChats(dt);

            // 4. Advance spawned and virtual off-screen walking along NavMesh paths.
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var s = boot.Slots[i];
                if (s == talking || s.agentState == AgentState.Chatting) continue;
                if (s.member != null) TickSpawned(s, dt);
                else TickVirtual(s, dt);
            }

            // 5. Update animation and cloth LOD by distance from player (never on player).
            UpdateLod();

            // 6. Pick the closest overheard NPC exchange within AmbientRange.
            UpdateAmbient();

            // 7. Stage the chats within the near LOD; voice the one overheard.
            UpdateChatStaging();
        }

        void AssignGoal(CampusBootstrap.Slot s, CampusSchedule.DaySlot daySlot)
        {
            s.assignedSlot = daySlot;
            s.hasAssignedSlot = true;
            var target = schedule.TargetFor(s.data.cid, daySlot);
            Vector3 resolved;
            if (navMesh != null && navMesh.SampleFloor(target.position, out var snapped, 8f))
                resolved = snapped;
            else
                resolved = openSpot != null ? openSpot(target.position) : target.position;
            s.goal = resolved;
            s.goalYaw = target.yaw;

            var from = CurrentPosition(s);
            if (FlatDistance(from, s.goal) <= ArriveRadius)
            {
                s.path.Clear();
                s.cornerIndex = 0;
                s.agentState = AgentState.Idle;
            }
            else
            {
                BuildPath(s, from, s.goal);
            }
        }

        void BuildPath(CampusBootstrap.Slot s, Vector3 from, Vector3 to, bool keepStuckCount = false)
        {
            s.path.Clear();
            s.stuckTimer = 0f;
            s.stuckCheckPos = from;
            if (!keepStuckCount) s.stuckCount = 0;

            if (navMesh != null && navMesh.TryFindPath(from, to, s.path) && s.path.Count > 0)
            {
                s.cornerIndex = s.path.Count > 1 ? 1 : 0;
                s.agentState = AgentState.Walking;
                return;
            }

            // Graceful fallback when NavMesh data is unavailable or a path cannot be built.
            var safeTo = openSpot != null ? openSpot(to) : to;
            s.path.Add(from);
            s.path.Add(safeTo);
            s.cornerIndex = 1;
            s.agentState = AgentState.Walking;
        }

        void TickSpawned(CampusBootstrap.Slot s, float dt)
        {
            var m = s.member;
            var pos = m.transform.position;

            if (s.agentState == AgentState.Walking && s.path.Count > 0)
            {
                while (s.cornerIndex < s.path.Count - 1 && FlatDistance(pos, s.path[s.cornerIndex]) < CornerReach)
                    s.cornerIndex++;

                var targetCorner = s.path[Mathf.Min(s.cornerIndex, s.path.Count - 1)];
                bool lastCorner = s.cornerIndex >= s.path.Count - 1;
                float dist = FlatDistance(pos, targetCorner);

                if (lastCorner && dist <= ArriveRadius)
                {
                    s.path.Clear();
                    s.cornerIndex = 0;
                    s.agentState = AgentState.Idle;
                    m.wantSpeed = 0f;
                    m.wantYaw = s.goalYaw;
                }
                else
                {
                    var d = targetCorner - pos;
                    m.wantYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
                    m.wantSpeed = m.WalkSpeed > 0.01f ? m.WalkSpeed : VirtualWalkSpeed;

                    s.stuckTimer += dt;
                    if (s.stuckTimer >= StuckInterval)
                    {
                        float moved = FlatDistance(pos, s.stuckCheckPos);
                        s.stuckTimer = 0f;
                        s.stuckCheckPos = pos;
                        if (moved < StuckMinMove)
                        {
                            // blocked (you, or another member, on her spot or in her way): a new path, and if that
                            // doesn't help she stops, near her spot after two tries and anywhere after four, rather
                            // than walk in place; her next goal (the next slot, the end of a talk) sets her off again
                            s.stuckCount++;
                            if ((s.stuckCount >= 2 && FlatDistance(pos, s.goal) <= 3.5f) || s.stuckCount >= 4)
                            {
                                s.path.Clear();
                                s.agentState = AgentState.Idle;
                                m.wantSpeed = 0f;
                                m.wantYaw = s.goalYaw;
                            }
                            else
                            {
                                BuildPath(s, pos, s.goal, keepStuckCount: true);
                            }
                        }
                        else
                        {
                            s.stuckCount = 0;
                        }
                    }
                }
            }
            else
            {
                m.wantSpeed = 0f;
                m.wantYaw = s.goalYaw;
            }

            // Keep slot.spot and slot.yaw live so the minimap and streaming track her position.
            s.spot = m.transform.position;
            s.yaw = m.transform.eulerAngles.y;
        }

        void TickVirtual(CampusBootstrap.Slot s, float dt)
        {
            if (s.agentState != AgentState.Walking || s.path.Count == 0 || dt <= 0f) return;

            float remain = VirtualWalkSpeed * dt;
            while (remain > 0f && s.cornerIndex < s.path.Count)
            {
                var corner = s.path[s.cornerIndex];
                var diff = corner - s.spot;
                float flat = FlatDistance(s.spot, corner);
                if (flat <= remain || flat < 0.05f)
                {
                    if (flat > 0.01f) s.yaw = Mathf.Atan2(diff.x, diff.z) * Mathf.Rad2Deg;
                    s.spot = corner;
                    remain -= flat;
                    s.cornerIndex++;
                }
                else
                {
                    s.yaw = Mathf.Atan2(diff.x, diff.z) * Mathf.Rad2Deg;
                    s.spot = Vector3.MoveTowards(s.spot, corner, remain);
                    remain = 0f;
                }
            }

            if (s.cornerIndex >= s.path.Count)
            {
                // (at her goal, unless the path was partial: then she stays where it ended, not put through a wall)
                if (FlatDistance(s.spot, s.goal) <= ArriveRadius) s.spot = s.goal;
                s.yaw = s.goalYaw;
                s.path.Clear();
                s.cornerIndex = 0;
                s.agentState = AgentState.Idle;
            }
        }

        void UpdatePairChats(float dt)
        {
            float now = Time.time;

            // Advance existing chats (each pair processed once by ordering cid).
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var a = boot.Slots[i];
                if (a.agentState != AgentState.Chatting) continue;
                var b = a.chatPartner;
                if (b == null || b.chatPartner != a || !boot.Slots.Contains(b) || a == boot.Talking || b == boot.Talking)
                {
                    EndPairChat(a, applyCooldown: false);
                    continue;
                }
                if (a.data.cid > b.data.cid) continue;
                if (a.chatWalker != null)
                {
                    Approach(a, b, dt);
                    continue;
                }

                var posA = CurrentPosition(a);
                var posB = CurrentPosition(b);
                float yawA = Mathf.Atan2(posB.x - posA.x, posB.z - posA.z) * Mathf.Rad2Deg;
                float yawB = Mathf.Atan2(posA.x - posB.x, posA.z - posB.z) * Mathf.Rad2Deg;
                a.yaw = yawA;
                b.yaw = yawB;
                // (unless you watch it through the story's cameras: its turns are theirs, TalkCamera)
                bool watched = boot.TalkCam != null && boot.TalkCam.Holds && boot.TalkCam.Chat == a;
                if (a.member != null) { a.member.wantSpeed = 0f; if (!watched) a.member.wantYaw = yawA; a.spot = a.member.transform.position; }
                if (b.member != null) { b.member.wantSpeed = 0f; if (!watched) b.member.wantYaw = yawB; b.spot = b.member.transform.position; }

                // (a staged chat's clock waits for its line's voice and motions to load, as the reader waits for its stage)
                var staging = boot.stageChats ? boot.Staging : null;
                if (staging == null || !staging.ChatHolding(a)) a.chatTimer += dt;
                b.chatTimer = a.chatTimer;
                if (a.chatTimer >= a.chatLineSeconds)
                {
                    a.chatTimer = 0f;
                    b.chatTimer = 0f;
                    a.chatLineIndex++;
                    b.chatLineIndex = a.chatLineIndex;
                    if (a.chatTalk == null || a.chatLineIndex >= a.chatTalk.lines.Count)
                    {
                        EndPairChat(a, applyCooldown: true);
                        continue;
                    }
                    a.chatLineSeconds = b.chatLineSeconds = LineLength(a.chatTalk, a.chatLineIndex);
                }
                staging?.ChatAt(a, a.chatLineIndex, a.chatTimer);
            }

            // Detect new meetings between spawned non-talking NPCs off cooldown.
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var a = boot.Slots[i];
                if (a.member == null || a == boot.Talking || a.agentState == AgentState.Chatting || now < a.chatCooldownUntil)
                    continue;

                for (int j = i + 1; j < boot.Slots.Count; j++)
                {
                    var b = boot.Slots[j];
                    if (b.member == null || b == boot.Talking || b.agentState == AgentState.Chatting || now < b.chatCooldownUntil)
                        continue;

                    if (FlatDistance(a.member.transform.position, b.member.transform.position) > MeetingDistance)
                        continue;

                    // an exchange the story has between them where they are (its background or 3D set: the campus
                    // place, make_campus_npcs.py), else one from elsewhere at school
                    var place = schedule.PlaceAt((a.member.transform.position + b.member.transform.position) * 0.5f);
                    bool atPlace = false;
                    var exchange = boot.Talks != null ? boot.Talks.LoadPairExchange(a.data.cid, b.data.cid, place, out atPlace) : null;
                    if (exchange == null || exchange.lines == null || exchange.lines.Count == 0)
                        continue;

                    StartPairChat(a, b, exchange, place, atPlace);
                    break;
                }
            }
        }

        void StartPairChat(CampusBootstrap.Slot a, CampusBootstrap.Slot b, CampusTalks.Talk exchange, string place, bool atPlace)
        {
            a.chatPlace = b.chatPlace = place;
            a.chatAtPlace = b.chatAtPlace = atPlace;
            a.agentState = AgentState.Chatting;
            b.agentState = AgentState.Chatting;
            a.chatPartner = b;
            b.chatPartner = a;
            a.chatTalk = exchange;
            b.chatTalk = exchange;
            a.chatLineIndex = 0;
            b.chatLineIndex = 0;
            a.chatTimer = 0f;
            b.chatTimer = 0f;
            a.chatLineSeconds = b.chatLineSeconds = LineLength(exchange, 0);
            string closing = BeginApproach(a, b, exchange);

            var posA = CurrentPosition(a);
            var posB = CurrentPosition(b);
            float yawA = Mathf.Atan2(posB.x - posA.x, posB.z - posA.z) * Mathf.Rad2Deg;
            float yawB = Mathf.Atan2(posA.x - posB.x, posA.z - posB.z) * Mathf.Rad2Deg;
            a.yaw = yawA;
            b.yaw = yawB;
            if (a.member != null) { a.member.wantSpeed = 0f; a.member.wantYaw = yawA; }
            if (b.member != null) { b.member.wantSpeed = 0f; b.member.wantYaw = yawB; }
            Debug.Log(atPlace
                ? $"[campus] {a.data.name} and {b.data.name} met at the {place} for a {exchange.lines.Count}-line exchange the story has there"
                : $"[campus] {a.data.name} and {b.data.name} met {(place != null ? $"at the {place}, where the story has no exchange of theirs" : "away from the story's campus places")}: " +
                  $"a {exchange.lines.Count}-line exchange from elsewhere at school");
            if (closing != null) Debug.Log("[campus] " + closing);
        }

        /// <summary>
        /// Where the story first stands the two of a chat (each one's first showing in its shots), how far apart on the
        /// flat; null where it doesn't show both.
        /// </summary>
        public static float? StoryGap(CampusTalks.Talk t, int cidA, int cidB)
        {
            var first = TalkCamera.FirstPoses(t, cidA, cidB);
            return first.TryGetValue(cidA, out var pa) && first.TryGetValue(cidB, out var pb) ? FlatDistance(pa.at, pb.at) : (float?)null;
        }

        /// <summary>
        /// A chat's two farther apart than its story's gap (StoryGap, at least MinGap) by more than GapSlack and her walk's
        /// stopping distance: the one who was walking as they met (both or neither: the second; her walk loaded) walks
        /// toward the other; its first line waits (Approach). What it logs, or null where they're near enough.
        /// </summary>
        string BeginApproach(CampusBootstrap.Slot a, CampusBootstrap.Slot b, CampusTalks.Talk t)
        {
            if (a.member == null || b.member == null || !(StoryGap(t, a.data.cid, b.data.cid) is float story)) return null;
            bool aWalks = a.member.wantSpeed > 0.01f && b.member.wantSpeed <= 0.01f;
            var (walker, stayer) = aWalks ? (a, b) : (b, a);
            var wm = walker.member;
            if (wm.WalkSpeed <= 0.01f) return null;
            float gap = Mathf.Max(MinGap, story);
            float d = FlatDistance(wm.transform.position, stayer.member.transform.position);
            if (d <= gap + Mathf.Max(GapSlack, wm.StopDistance)) return null;
            a.chatWalker = b.chatWalker = walker;
            (a.chatWalkGap, a.chatWalkTime, a.chatWalkLeft, a.chatWalkStall) = (gap, 0, d - gap, 0);
            return $"{walker.data.name} closes {d - gap:F2} m to {stayer.data.name}, to the {gap:F2} m their story stands them at";
        }

        /// <summary>
        /// The two closing (BeginApproach; `a` the key): the walker on toward the other, where she stands now (she may
        /// still be coming to a stand herself), and the other turned to her. The walker's asked to stand her walk's
        /// stopping distance short of the gap; the first line once she stands, or after ApproachLimit, or once she's got
        /// no nearer for StallLimit (something in her way).
        /// </summary>
        void Approach(CampusBootstrap.Slot a, CampusBootstrap.Slot b, float dt)
        {
            var walker = a.chatWalker;
            var stayer = walker == a ? b : a;
            var wm = walker.member;
            var sm = stayer.member;
            if (wm == null || sm == null)
            {
                a.chatWalker = b.chatWalker = null;
                return;
            }
            a.chatWalkTime += dt;
            var toStayer = sm.transform.position - wm.transform.position;
            toStayer.y = 0;
            float left = toStayer.magnitude - a.chatWalkGap;
            if (left < a.chatWalkLeft - 0.05f) (a.chatWalkLeft, a.chatWalkStall) = (left, 0);
            else a.chatWalkStall += dt;
            sm.wantSpeed = 0f;
            sm.wantYaw = Mathf.Atan2(-toStayer.x, -toStayer.z) * Mathf.Rad2Deg;
            bool walking = left > wm.StopDistance && a.chatWalkTime < ApproachLimit && a.chatWalkStall < StallLimit;
            if (walking)
            {
                wm.wantYaw = Mathf.Atan2(toStayer.x, toStayer.z) * Mathf.Rad2Deg;
                wm.wantSpeed = wm.WalkSpeed;
            }
            else wm.wantSpeed = 0f;
            // (the minimap and streaming follow them)
            (walker.spot, walker.yaw) = (wm.transform.position, wm.transform.eulerAngles.y);
            (stayer.spot, stayer.yaw) = (sm.transform.position, sm.transform.eulerAngles.y);
            if (walking || (!wm.Standing && a.chatWalkTime < ApproachLimit + 1)) return;
            a.chatWalker = b.chatWalker = null;
            Debug.Log($"[campus] {walker.data.name} closed to {stayer.data.name} in {a.chatWalkTime:F1} s, {FlatDistance(wm.transform.position, sm.transform.position):F2} m apart" +
                      (left > wm.StopDistance + GapSlack ? $" ({left:F2} m short: something in her way)" : ""));
        }

        /// <summary>
        /// End a pair's chat. With `resume`, both go on to their goals (ResumeAfterChat skips the one you're talking to);
        /// without, the caller gives them new goals itself (a change of slot).
        /// </summary>
        void EndPairChat(CampusBootstrap.Slot s, bool applyCooldown, bool resume = true)
        {
            var p = s.chatPartner;
            boot.Staging?.EndChat(p != null && p.data.cid < s.data.cid ? p : s);
            float until = Time.time + ChatCooldownSeconds;
            ClearChatFields(s, applyCooldown ? until : s.chatCooldownUntil);
            bool paired = p != null && p.chatPartner == s;
            if (paired) ClearChatFields(p, applyCooldown ? until : p.chatCooldownUntil);
            if (!resume) return;
            ResumeAfterChat(s);
            if (paired) ResumeAfterChat(p);
        }

        static void ClearChatFields(CampusBootstrap.Slot s, float cooldownUntil)
        {
            s.chatPartner = null;
            s.chatTalk = null;
            s.chatPlace = null;
            s.chatAtPlace = false;
            s.chatLineIndex = 0;
            s.chatTimer = 0f;
            s.chatLineSeconds = 0f;
            s.chatWalker = null;
            s.chatCooldownUntil = cooldownUntil;
            if (s.agentState == AgentState.Chatting) s.agentState = AgentState.Idle;
        }

        void ResumeAfterChat(CampusBootstrap.Slot s)
        {
            if (s == null || s == boot.Talking || !s.hasAssignedSlot) return;
            var pos = CurrentPosition(s);
            if (FlatDistance(pos, s.goal) > ArriveRadius) BuildPath(s, pos, s.goal);
            else s.agentState = AgentState.Idle;
        }

        void UpdateLod()
        {
            var playerPos = boot.Player.transform.position;
            float nearLod = NearLodDistance;
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var m = boot.Slots[i].member;
                if (m == null) continue;
                float d = Vector3.Distance(m.transform.position, playerPos);
                // (a band of LodBand m round each threshold: a member walking along one doesn't flip her cloth on and off,
                // and each time MagicaCloth is enabled again its simulation starts over)
                int was = m.LodLevel;
                float toMid = nearLod + (was == 0 ? LodBand : -LodBand);
                float toFar = MidLodDistance + (was == 2 ? -LodBand : LodBand);
                int level = d <= toMid ? 0 : d <= toFar ? 1 : 2;
                if (level != was) m.SetLod(level);
            }
        }

        void UpdateAmbient()
        {
            if (boot.Talking != null
                || (boot.Hud != null && (boot.Hud.MenuOpen || boot.Hud.MapOpen))
                || (boot.Menu != null && boot.Menu.Open))
            {
                ActiveAmbient = null;
                return;
            }

            var playerPos = boot.Player.transform.position;
            AmbientBubble? best = null;
            // (the chat you watch through the story's cameras is the one overheard, wherever the others are)
            var watched = Watched;
            float bestDist = watched != null ? float.MaxValue : AmbientRange;

            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var a = boot.Slots[i];
                if (a.agentState != AgentState.Chatting || a.chatPartner == null || a.chatTalk == null) continue;
                var b = a.chatPartner;
                // (nothing's said yet while they close to their story's gap)
                if (a.data.cid > b.data.cid || a.chatWalker != null || (watched != null && a != watched)) continue;
                if (a.chatLineIndex < 0 || a.chatLineIndex >= a.chatTalk.lines.Count) continue;

                var mid = (CurrentPosition(a) + CurrentPosition(b)) * 0.5f;
                float d = Vector3.Distance(playerPos, mid);
                if (d < bestDist)
                {
                    var line = a.chatTalk.lines[a.chatLineIndex];
                    string speakerJa = boot.Talks != null ? boot.Talks.SpeakerName(line.speaker, a.data.cid) : a.data.ja;
                    bestDist = d;
                    best = new AmbientBubble
                    {
                        cidA = a.data.cid,
                        cidB = b.data.cid,
                        speakerJa = speakerJa,
                        lineJa = line.ja ?? "",
                        lineEn = line.en ?? "",
                        distance = d,
                        worldPosition = mid,
                    };
                }
            }

            ActiveAmbient = best;
        }

        /// <summary>
        /// Each chat staged while its middle is within the near LOD of you (and let go 1.5 m past it, LodBand), so its
        /// bundles load only there; the one whose chip shows heard, its loudness falling to nothing at AmbientRange.
        /// </summary>
        void UpdateChatStaging()
        {
            var staging = boot.Staging;
            if (staging == null || !boot.stageChats) return;
            // (one whose chat is over however it ended, or whose key isn't the pair's lower id any more, let go)
            if (staging.ChatCount > 0)
            {
                stale.Clear();
                foreach (var a in staging.StagedChats)
                    if (a.agentState != AgentState.Chatting || a.chatPartner == null || a.data.cid > a.chatPartner.data.cid) stale.Add(a);
                foreach (var a in stale) staging.EndChat(a);
            }
            var playerPos = boot.Player.transform.position;
            float near = NearLodDistance;
            CampusBootstrap.Slot heard = null;
            for (int i = 0; i < boot.Slots.Count; i++)
            {
                var a = boot.Slots[i];
                if (a.agentState != AgentState.Chatting || a.chatPartner == null || a.chatTalk == null) continue;
                var b = a.chatPartner;
                // (staged once they've closed to their story's gap: a story motion and a stride never show together)
                if (a.data.cid > b.data.cid || a.chatWalker != null) continue;
                bool staged = staging.Staged(a);
                if (a.member == null || b.member == null)
                {
                    if (staged) staging.EndChat(a);
                    continue;
                }
                float d = Vector3.Distance(playerPos, (a.member.transform.position + b.member.transform.position) * 0.5f);
                // (the one you watch stays staged however far aside you stepped)
                bool watched = a == Watched;
                if (!staged && (d <= near || watched)) staging.BeginChat(a, b, a.chatTalk, a.chatLineIndex, a.chatTimer);
                else if (staged && d > near + LodBand && !watched) staging.EndChat(a);
                if (ActiveAmbient is AmbientBubble ab && ab.cidA == a.data.cid) heard = a;
            }
            // (watched through the story's cameras, heard as the story plays it: at full loudness)
            staging.HearChat(heard, heard != null && heard == Watched ? 1 : ActiveAmbient is AmbientBubble on ? 1 - on.distance / AmbientRange : 0);
        }

        /// <summary>The chat you watch through the story's cameras (#164, its lower id's slot), or null.</summary>
        CampusBootstrap.Slot Watched => boot.TalkCam != null && boot.TalkCam.Watching ? boot.TalkCam.Chat : null;

        readonly System.Collections.Generic.List<CampusBootstrap.Slot> stale = new System.Collections.Generic.List<CampusBootstrap.Slot>();

        static Vector3 CurrentPosition(CampusBootstrap.Slot s) =>
            s.member != null ? s.member.transform.position : s.spot;

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
