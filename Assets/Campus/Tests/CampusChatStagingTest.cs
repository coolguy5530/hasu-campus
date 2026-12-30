using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HasuCampus;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// #127 in play mode: the members' own chats on the living campus play their lines as the story does. In the morning
/// Rurino and Hime meet at the school front for their first exchange there (npcs-1033.json, 104-ep3-part5 line 25:
/// "あれ？ そういえば姫芽ちゃんって……", Hime's 12.5 s "えっ…………みらくらぱーく！ですけど……", four lines with their
/// commands), you 4.5 m from them. Met 2.3 m apart at their spots, they first close to the 0.6 m their story stands them
/// at (#164), nothing staged or said meanwhile. Each line puts the cued motions and expressions on both, their commands run at their
/// times, its voice is heard (at the speaker, at the loudness your distance gives) and only the speaker's mouth flaps; a
/// line stays up until its voice is over and the reader's auto delay after it. The walking motion both are in as it
/// starts (前に歩き入る) isn't played, as no seated, walking or lying one is. At the end both go back to standing and
/// their live faces. Then their next exchange, begun with you 30 m off, isn't staged (nothing loads) until you come
/// within the near LOD partway through a line, when it picks up there, and goes back to standing as you leave. Clips for
/// the PR in out/clips/chat-rurino-hime/ and chat-rurino-hime-faces/ (close on whoever speaks), the voices mixed in at
/// their loudness; with CAMPUS_CHAT_BEFORE=1, the same chat as before #127 (-before: both standing, silent, a line
/// every 3.2 s).
///   [CAMPUS_HUD_SHOTS=1] [CAMPUS_CHAT_BEFORE=1] node tools/run_unity.mjs -runTests -testPlatform PlayMode \
///     -testFilter CampusChatStagingTest -testResults "$PWD/out/results.xml" -logFile "$PWD/out/unity.log"
/// </summary>
public class CampusChatStagingTest : CampusPlayModeTest
{
    const int Rurino = 1033, Hime = 1043;

    static void Log(string s) => Debug.Log("CAMPUS " + s);

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

    static IEnumerator Frames(int n)
    {
        for (int i = 0; i < n; i++) yield return null;
    }

    /// <summary>A motion's clips' prefix (mot_00_20640 → m_00_20640@).</summary>
    static string ClipOf(string motion) => motion.Replace("mot_", "m_") + "@";

    /// <summary>
    /// The motion and expression the story has her in, `t` s into a line (her cue's, then her commands run by then; a
    /// seated, walking or lying motion is passed over, null where she's had no other on the line).
    /// </summary>
    static (string motion, string emotion) Expected(CampusTalks.Line line, int cid, float t)
    {
        if (!line.cues.TryGetValue(cid, out var cue)) return (null, null);
        string motion = TalkStaging.Standing(cue.motion) ? cue.motion : null, emotion = cue.emotion;
        foreach (var ev in cue.events.Where(e => e.at <= t && !e.isLip))
            if (ev.isMotion) { if (TalkStaging.Standing(ev.name)) motion = ev.name; }
            else emotion = ev.name;
        return (motion, emotion);
    }

    /// <summary>Whether a command or the line's start changes her motion within `window` s before `t` (its crossfade may be under way).</summary>
    static bool Changing(CampusTalks.Line line, int cid, float t, float window = 0.7f) =>
        line.cues.TryGetValue(cid, out var cue) && ((cue.starts && t < window) || cue.events.Any(e => (e.isMotion || !e.isLip) && e.at <= t && t - e.at < window));

    [UnityTest, Timeout(1800000)]
    public IEnumerator RurinoAndHimeChatPlaysTheStory()
    {
        LogAssert.ignoreFailingMessages = true;
        Time.captureFramerate = 30;
        bool before = System.Environment.GetEnvironmentVariable("CAMPUS_CHAT_BEFORE") == "1";
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        var boot = new GameObject("Campus").AddComponent<CampusBootstrap>();
        boot.stageChats = !before;
        CampusBootstrap.VirtualStick = Vector2.zero;
        yield return null;
        var ui = HudShots(boot);
        float waited = 0;
        while (boot.state == CampusBootstrap.State.Loading && waited < 900) { yield return null; waited += Time.unscaledDeltaTime; }
        Assert.AreEqual(CampusBootstrap.State.Ready, boot.state, "the campus didn't load");
        var living = boot.Living;
        var staging = boot.Staging;
        Assert.IsNotNull(living, "no living campus");

        // every line of every meeting stays up at least as long as its voice (its part of a shared recording)
        if (!before)
        {
            int lines = 0, voiced = 0;
            foreach (var file in Directory.GetFiles(CampusTalks.DataDir, "npcs-*.json"))
                foreach (var n in Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file))["npcs"])
                    foreach (var t in n["meet"] ?? new Newtonsoft.Json.Linq.JArray())
                    {
                        var talk = new CampusTalks.Talk { lines = t["lines"].Select(CampusTalks.ParseLine).ToList() };
                        for (int i = 0; i < talk.lines.Count; i++)
                        {
                            var l = talk.lines[i];
                            lines++;
                            float length = CampusVoice.Seconds(l.voice);
                            if (length < 0) continue;
                            voiced++;
                            float part = (l.voiceEnd >= 0 ? Mathf.Min(l.voiceEnd, length) : length) - l.voiceStart;
                            Assert.GreaterOrEqual(CampusLiving.LineSeconds(talk, i), part - 1e-3f, $"{l.voice}'s line is shorter than its voice");
                        }
                    }
            Log($"{lines} meeting lines, {voiced} with their voice's file: each up at least as long as its voice");
            if (voiced == 0) Assert.Inconclusive("No Local/voice: run tools/make_talk_voices.py");
        }

        // the game's own descriptions: seated (着座腕組み), walking in (前に歩き入る) aren't played; standing ones are
        Assert.IsFalse(TalkStaging.Standing("mot_00_20210"), "a seated motion counts as standing");
        Assert.IsFalse(TalkStaging.Standing("mot_00_40040"), "a walking motion counts as standing");
        Assert.IsTrue(TalkStaging.Standing("mot_00_00270"), "a standing motion doesn't count as standing");
        // and as the site's words (#780): a step forward (一歩踏み出す) and a hand on someone seated (座っている人の頭を撫でる) are
        // standing; sitting on the floor (体育座り…), running up (駆け寄る) and lying on her back (仰向け) aren't
        Assert.IsTrue(TalkStaging.Standing("mot_00_20400"), "a step forward doesn't count as standing");
        Assert.IsTrue(TalkStaging.Standing("mot_00_06030"), "stroking a seated one's head doesn't count as standing");
        Assert.IsFalse(TalkStaging.Standing("mot_00_50151"), "sitting on the floor counts as standing");
        Assert.IsFalse(TalkStaging.Standing("mot_00_01860"), "running up counts as standing");
        Assert.IsFalse(TalkStaging.Standing("mot_00_50071"), "lying on her back counts as standing");

        // morning: Rurino and Hime's spots are 2.3 m apart at the school front, you watching from beside it
        boot.Schedule.SetPinned(CampusSchedule.DaySlot.Morning);
        living.ReplanAll();
        var rurino = boot.Slots.First(s => s.data.cid == Rurino);
        var hime = boot.Slots.First(s => s.data.cid == Hime);
        var watch = boot.NavMesh.SampleFloor(CampusSchedule.FrontEast + new Vector3(0f, 0f, -5.5f), 4f);
        boot.Player.PlaceAt(watch, Quaternion.LookRotation(CampusSchedule.FrontEast - watch).eulerAngles.y);
        // (nobody meets anybody until they're in place; both at their spots already, so they're built near you)
        foreach (var s in boot.Slots) s.chatCooldownUntil = float.MaxValue;
        foreach (var s in new[] { rurino, hime })
            if (s.member == null) { s.spot = s.goal; s.yaw = s.goalYaw; s.path.Clear(); s.agentState = CampusLiving.AgentState.Idle; }
        yield return Until(() => rurino.member != null && hime.member != null, 3600, "Rurino and Hime weren't built");
        foreach (var s in new[] { rurino, hime })
        {
            s.member.PlaceAt(s.goal, s.goalYaw);
            s.path.Clear();
            s.agentState = CampusLiving.AgentState.Idle;
        }
        yield return Frames(5);
        var mid = (rurino.member.transform.position + hime.member.transform.position) * 0.5f;
        var across = hime.member.transform.position - rurino.member.transform.position;
        across.y = 0f;
        var side = Vector3.Cross(Vector3.up, across.normalized);
        var view = mid + side * 3.6f + Vector3.up * 1.45f;
        var standAt = boot.NavMesh.SampleFloor(mid + side * 4.5f, 3f);
        boot.Player.PlaceAt(standAt, Quaternion.LookRotation(mid - standAt).eulerAngles.y);
        boot.Follow.enabled = false;
        cam.transform.position = view;
        cam.transform.LookAt(mid + Vector3.up * 1.1f);

        // close on whoever speaks: her face from 0.6 m in front
        var faceCam = new GameObject("Face camera").AddComponent<Camera>();
        faceCam.fieldOfView = 24;
        faceCam.nearClipPlane = 0.05f;
        CampusMember speaker = hime.member;
        void Aim()
        {
            var head = speaker.Animator.GetBoneTransform(HumanBodyBones.Head);
            var at = head.position + speaker.transform.up * 0.07f;
            faceCam.transform.position = at + speaker.transform.forward * 0.6f;
            faceCam.transform.LookAt(at);
        }
        Aim();
        string suffix = before ? "-before" : "";
        var clip = ClipRecorder.Begin($"chat-rurino-hime{suffix}", cam, ui);
        var faces = ClipRecorder.Begin($"chat-rurino-hime-faces{suffix}", faceCam);
        // (each voice heard into the clips at its loudness: from the frame it started to the one it stopped on)
        string playing = null;
        int startFrame = 0;
        float from = 0, gain = 1;
        void Heard()
        {
            var now = staging.ChatVoice(rurino);
            if (now == playing) return;
            if (playing != null)
            {
                float to = from + (clip.Frames - startFrame) / 30f;
                clip.Sound(CampusVoice.PathOf(playing), from, to, startFrame, gain);
                faces.Sound(CampusVoice.PathOf(playing), from, to, startFrame, gain);
            }
            playing = now;
            startFrame = clip.Frames;
            from = staging.ChatVoiceTime(rurino);
            gain = staging.ChatVolume(rurino);
        }

        yield return Frames(15);
        rurino.chatCooldownUntil = hime.chatCooldownUntil = 0;
        yield return Until(() => rurino.agentState == CampusLiving.AgentState.Chatting, 60, "Rurino and Hime didn't meet");
        Assert.AreSame(hime, rurino.chatPartner);
        Assert.IsTrue(rurino.chatAtPlace, "their exchange isn't the school front's");
        // (#164: 2.3 m apart at their spots, they first close to the 0.6 m their story stands them at; nothing's said meanwhile)
        float metAt = Vector3.Distance(Flat(rurino.member.transform.position), Flat(hime.member.transform.position));
        Assert.IsNotNull(rurino.chatWalker, "they didn't close to their story's gap");
        Assert.IsFalse(staging.Staged(rurino), "the chat was staged while they closed");
        Assert.IsNull(living.ActiveAmbient, "the chip showed a line while they closed");
        yield return Until(() => rurino.chatWalker == null || rurino.agentState != CampusLiving.AgentState.Chatting, 180, "they didn't close within ApproachLimit");
        Assert.AreEqual(CampusLiving.AgentState.Chatting, rurino.agentState, "their chat ended while they closed to their story's gap");
        Assert.IsTrue(rurino.member.Standing && hime.member.Standing, "the first line began before they stood");
        float gap = CampusLiving.StoryGap(rurino.chatTalk, Rurino, Hime).Value;
        float closed = Vector3.Distance(Flat(rurino.member.transform.position), Flat(hime.member.transform.position));
        Log($"met {metAt:F2} m apart, closed to {closed:F2} m (their story's gap {gap:F2} m)");
        Assert.AreEqual(Mathf.Max(CampusLiving.MinGap, gap), closed, 0.25f, "not at their story's gap");
        Assert.AreEqual(0, rurino.chatLineIndex);
        mid = (rurino.member.transform.position + hime.member.transform.position) * 0.5f;
        var chat = rurino.chatTalk;
        Log($"the chat: {string.Join(" / ", chat.lines.Select(l => $"{l.speaker} {l.ja.Replace('\n', ' ')} ({l.voice}, {CampusVoice.Seconds(l.voice):F2} s) [{string.Join(", ", l.cues.Select(c => $"{c.Key}: {c.Value.motion}{(c.Value.starts ? " starts" : "")} {c.Value.emotion} ev {c.Value.events.Count}"))}]"))}");
        Assert.AreEqual(4, chat.lines.Count);
        Assert.AreEqual("vo_adv_10400305_0314_m1033_01@rurino", chat.lines[0].voice, "not the exchange this films");
        var ginkoStanding = rurino.member.transform.InverseTransformPoint(rurino.member.Animator.GetBoneTransform(HumanBodyBones.RightHand).position);

        // line by line: its motions, expressions and commands, its voice, the speaker's flap, how long it stays up
        var members = new Dictionary<int, CampusMember> { [Rurino] = rurino.member, [Hime] = hime.member };
        int index = -1, lineFrames = 0, audible = 0, pulses = 0, otherFlaps = 0, checks = 0, frames = 0;
        float was = 0;
        var weights = new HashSet<float>();
        var lengths = new List<float>();
        var seenVoice = new HashSet<string>();
        CampusMember other = null;
        string shape = null;
        while (rurino.agentState == CampusLiving.AgentState.Chatting && frames < 3000)
        {
            if (rurino.chatLineIndex != index)
            {
                if (index >= 0) lengths.Add(lineFrames / 30f);
                if (index >= 0 && !before)
                    Log($"line {index + 1}: up {lineFrames / 30f:F2} s (LineSeconds {CampusLiving.LineSeconds(chat, index):F2}), audible {audible / 30f:F2} s, " +
                        $"{speaker.name}'s mouth {pulses} pulses ({string.Join(", ", weights.OrderBy(x => x))}), {other.name}'s {otherFlaps} frames");
                if (index >= 0 && !before)
                {
                    Assert.Greater(audible, 10, $"line {index + 1}'s voice was never audible");
                    Assert.Greater(pulses, 2, $"{speaker.name}'s mouth didn't flap on line {index + 1}");
                    Assert.AreEqual(0, otherFlaps, $"{other.name}, listening, flapped her mouth on line {index + 1}");
                }
                index = rurino.chatLineIndex;
                lineFrames = audible = pulses = otherFlaps = 0;
                weights.Clear();
                var l = chat.lines[index];
                speaker = members[l.speaker];
                other = speaker == rurino.member ? hime.member : rurino.member;
                shape = speaker.StoryFace?.LipShape;
                was = shape != null ? speaker.Face.ShapeWeight(shape) : 0;
                Aim();
            }
            yield return null;
            frames++;
            lineFrames++;
            Aim();
            Heard();
            if (before || rurino.agentState != CampusLiving.AgentState.Chatting || rurino.chatLineIndex != index) continue;
            var line = chat.lines[index];
            float t = rurino.chatTimer;
            Assert.IsTrue(staging.Staged(rurino), "the chat isn't staged 4.5 m from you");
            if (staging.ChatVoice(rurino) != null)
            {
                seenVoice.Add(staging.ChatVoice(rurino));
                Assert.AreEqual(line.voice, staging.ChatVoice(rurino), $"line {index + 1} plays another line's voice");
                Assert.AreEqual(1 - Vector3.Distance(boot.Player.transform.position, mid) / CampusLiving.AmbientRange, staging.ChatVolume(rurino), 0.05f, "not as loud as you are near");
                var source = staging.ChatSource(rurino);
                Assert.Less(Vector3.Distance(source.transform.position, speaker.Animator.GetBoneTransform(HumanBodyBones.Head).position), 0.05f, "the voice isn't at the speaker");
            }
            if (staging.ChatAudible(rurino)) audible++;
            if (other.StoryFace != null && other.StoryFace.LipSyncing) otherFlaps++;
            if (shape != null && speaker.StoryFace != null && speaker.StoryFace.LipSyncing)
            {
                float w = speaker.Face.ShapeWeight(shape);
                if (!Mathf.Approximately(w, was)) { pulses++; weights.Add(w); }
                was = w;
            }
            // (where no crossfade or transition is under way: each in the motion and expression the story has her in by now)
            foreach (var kv in members)
            {
                if (staging.ChatHolding(rurino) || Changing(line, kv.Key, t)) continue;
                var (motion, emotion) = Expected(line, kv.Key, t);
                if (motion != null)
                {
                    Assert.IsTrue(kv.Value.Acting, $"{kv.Value.name} isn't in her motion {t:F1} s into line {index + 1}");
                    StringAssert.StartsWith(ClipOf(motion), kv.Value.ActClip, $"{kv.Value.name} {t:F1} s into line {index + 1}");
                    checks++;
                }
                if (emotion != null)
                {
                    Assert.IsNotNull(kv.Value.StoryFace, $"{kv.Value.name}'s face isn't the story's");
                    Assert.AreEqual(emotion, kv.Value.StoryFace.Target, $"{kv.Value.name}'s expression {t:F1} s into line {index + 1}");
                }
            }
        }
        lengths.Add(lineFrames / 30f);
        Assert.AreNotEqual(CampusLiving.AgentState.Chatting, rurino.agentState, "the chat didn't end");
        Log($"lines up {string.Join(", ", lengths.Select(x => $"{x:F2}"))} s; {checks} frames checked against the story; voices heard {string.Join(", ", seenVoice)}");
        if (before)
        {
            Assert.AreEqual(0, staging.ChatCount, "a chat was staged with stageChats off");
            Assert.IsFalse(rurino.member.Acting, "Rurino acted with stageChats off");
            for (int i = 0; i < lengths.Count; i++) Assert.AreEqual(CampusLiving.ChatLineSeconds, lengths[i], 0.1f, "not a line every 3.2 s");
        }
        else
        {
            Assert.Greater(checks, 300, "too few frames checked");
            Assert.AreEqual(chat.lines.Count, seenVoice.Count, "not every line's voice was heard");
            // (each line up for its voice and the auto delay; the last, Hime's, ends in her command 5 s in)
            for (int i = 0; i < lengths.Count; i++)
                Assert.GreaterOrEqual(lengths[i], CampusVoice.Seconds(chat.lines[i].voice) - chat.lines[i].voiceStart + CampusLiving.AutoDelay - 0.1f, $"line {i + 1} cut its voice short");
            StringAssert.StartsWith("m_00_30101@", hime.member.ActClip, "Hime's last command didn't run");
        }

        // the chat's over: back to standing over the crossfade, then the live faces
        for (int f = 0; f < 19; f++) { yield return null; Aim(); }
        if (!before)
        {
            Log($"0.63 s after: Rurino acting {rurino.member.Acting} ({rurino.member.ActWeight:F2}), story face {rurino.member.StoryFace != null}; Hime {hime.member.Acting} ({hime.member.ActWeight:F2}), {hime.member.StoryFace != null}");
            Assert.AreEqual(0, staging.ChatCount, "the chat is still staged");
            Assert.AreEqual(0, rurino.member.ActWeight, 1e-3f, "Rurino isn't back to standing");
            Assert.AreEqual(0, hime.member.ActWeight, 1e-3f, "Hime isn't back to standing");
            Assert.IsNull(rurino.member.StoryFace, "Rurino's live face isn't back");
            Assert.IsNull(hime.member.StoryFace, "Hime's live face isn't back");
        }
        for (int f = 0; f < 30; f++) { yield return null; Aim(); }
        clip.End();
        faces.End();
        Object.Destroy(faceCam.gameObject);
        if (before)
        {
            CampusBootstrap.VirtualStick = null;
            yield break;
        }
        Assert.IsFalse(staging.Loaded("mot_02_00050"), "the chat's motions weren't let go");
        Assert.IsFalse(staging.Loaded("mot_00_40040"), "a walking motion was loaded");

        // CampusVoice.Seconds, read from the Ogg's pages, is the clip's own length
        AudioClip decoded = null;
        yield return CampusVoice.Load(chat.lines[0].voice, c => decoded = c);
        Assert.IsNotNull(decoded);
        Assert.AreEqual(decoded.length, CampusVoice.Seconds(chat.lines[0].voice), 0.01f, "CampusVoice.Seconds isn't the clip's length");
        Object.Destroy(decoded);

        // their next exchange, begun with you 30 m off: not staged, nothing loaded for it
        var far = boot.NavMesh.SampleFloor(mid + side * 30f, 6f);
        boot.Player.PlaceAt(far, 0);
        yield return Frames(3);
        rurino.chatCooldownUntil = hime.chatCooldownUntil = 0;
        yield return Until(() => rurino.agentState == CampusLiving.AgentState.Chatting, 60, "Rurino and Hime didn't meet again");
        Assert.AreSame(hime, rurino.chatPartner);
        Log($"next chat, from {Vector3.Distance(boot.Player.transform.position, mid):F1} m: {string.Join(" / ", rurino.chatTalk.lines.Select(l => l.ja.Replace('\n', ' ')))}");
        yield return Frames(5);
        Assert.IsFalse(staging.Staged(rurino), "a chat 30 m off was staged");
        Assert.AreEqual(0, staging.ChatHeld(rurino).Count);
        Assert.IsFalse(rurino.member.Acting, "Rurino acts in a chat 30 m off");
        Assert.IsNull(rurino.member.StoryFace, "Rurino has the story face in a chat 30 m off");
        // (partway through a line, you come within the near LOD: it picks up there)
        yield return Until(() => rurino.chatTimer > 0.8f || rurino.agentState != CampusLiving.AgentState.Chatting, 300, "the line didn't run");
        Assert.AreEqual(CampusLiving.AgentState.Chatting, rurino.agentState, "the next chat ended within 0.8 s");
        boot.Player.PlaceAt(standAt, Quaternion.LookRotation(mid - standAt).eulerAngles.y);
        yield return null;
        Assert.IsTrue(staging.Staged(rurino), "the chat wasn't staged as you came near");
        int lateLine = rurino.chatLineIndex;
        Log($"staged {rurino.chatTimer:F2} s into line {lateLine + 1}");
        yield return Until(() => !staging.ChatHolding(rurino), 300, "the chat's loads didn't finish");
        yield return Frames(24);
        if (rurino.agentState == CampusLiving.AgentState.Chatting && rurino.chatLineIndex == lateLine)
        {
            var line = rurino.chatTalk.lines[lateLine];
            float t = rurino.chatTimer;
            foreach (var kv in members)
            {
                var (motion, emotion) = Expected(line, kv.Key, t);
                Log($"{t:F2} s into line {lateLine + 1}: {kv.Value.name} {kv.Value.ActClip} ({kv.Value.ActWeight:F2}; the story's {motion}), face {kv.Value.StoryFace?.Target} ({emotion})");
                if (motion != null && !Changing(line, kv.Key, t)) StringAssert.StartsWith(ClipOf(motion), kv.Value.ActClip, $"{kv.Value.name} didn't pick up her line's motion");
                if (emotion != null) Assert.AreEqual(emotion, kv.Value.StoryFace?.Target, $"{kv.Value.name} didn't pick up her line's expression");
            }
            if (staging.ChatVoice(rurino) != null)
                Assert.AreEqual(line.voiceStart + t, staging.ChatVoiceTime(rurino), 0.15f, "the voice didn't pick up where the line is");
        }
        else Log("the line ended before its check");
        // (and as you leave the near LOD, back to standing)
        if (rurino.agentState == CampusLiving.AgentState.Chatting)
        {
            boot.Player.PlaceAt(far, 0);
            yield return null;
            Assert.IsFalse(staging.Staged(rurino), "the chat stayed staged 30 m off");
            yield return Frames(19);
            Assert.AreEqual(0, rurino.member.ActWeight, 1e-3f, "Rurino isn't back to standing as you left");
            Assert.IsNull(rurino.member.StoryFace, "Rurino's live face isn't back as you left");
        }
        CampusBootstrap.VirtualStick = null;
    }

    protected override IEnumerator TearDownMore()
    {
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.path.StartsWith("Assets/school-resources")) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
