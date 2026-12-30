using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace HasuCampus
{
    /// <summary>
    /// M10e: the minigames' hosts (docs/campus-roadmap.md M10e; composed, the user's plan of 2026-12-29: a row in
    /// docs/data-not-from-the-dump.md). Where M10a–d had floor discs (CampusDoors), a member stands by each minigame's way
    /// in and asks you along: Rurino by the lake for the fishing, Kosuzu beside her for the rafting, Kozue in the club room
    /// for the tea, Kaho at her door in the dorm corridor for the boxes. Walking as the host, another takes her place
    /// (Hime, Sayaka, Sayaka; Kozue isn't one you walk as). Talking to her (E) plays her lines in the story's message window
    /// with her expressions (TalkStaging), unvoiced; the last line offers the minigame (CampusHud's Start pill) or Not now.
    /// The first talk with a host in a walk has her two or three lines, later ones her one-line invitation (Visits).
    /// Places (P) still goes straight into each minigame.
    ///
    /// The lines are composed for the walk (the game has no such scenes), in Japanese and English; the expressions are
    /// her EmotionData's own (FaceRig.EmotionDataOf). Each host stands in her standing motion from data/campus/npcs.json
    /// (Kozue, who isn't in it, in the usual standing one).
    /// </summary>
    public static class MinigameHosts
    {
        /// <summary>One line: her expression (an EmotionData emotion's name), the Japanese and the English.</summary>
        public readonly struct Say
        {
            public readonly string emotion, ja, en;
            public Say(string emotion, string ja, string en) { this.emotion = emotion; this.ja = ja; this.en = en; }
        }

        /// <summary>Who hosts: her character id, names (English, and as the message window writes it), standing motion and lines.</summary>
        public sealed class Cast
        {
            public int cid;
            public string name, ja, idle;
            public Say[] first, again;

            /// <summary>Her as a member to meet (CampusBootstrap.Slot's data): no talks of her own, no reader parts.</summary>
            public CampusTalks.Member Member() => new CampusTalks.Member { cid = cid, name = name, ja = ja, idle = idle, parts = new string[0] };
        }

        /// <summary>A minigame's host: where she stands (a logical place, and a point there or a door leaf), who, and the offer.</summary>
        public sealed class Host
        {
            /// <summary>The minigame (its place id) and the place she stands in.</summary>
            public string place, parent;
            public CampusDoors.DoorKind kind;
            /// <summary>Where: a point in the parent's space, or a step out from a set's door leaf (CampusDoors.LeafStep).</summary>
            public Vector3 at;
            public string leaf;
            public Cast primary, backup;
            /// <summary>The offer: the Start pill's words and the prompt's second half ("Go fishing").</summary>
            public string offer;

            /// <summary>Who hosts for you: her, unless you're walking as her (then her backup, where she has one).</summary>
            public Cast For(int playerCid) => playerCid == primary.cid && backup != null ? backup : primary;
        }

        // (the hosts' names as the roster has them: data/campus/npcs.json; Kozue as TeaParty's cast has her)
        static Cast Kaho(params Say[][] lines) => new Cast { cid = 1031, name = "Kaho", ja = "花帆", idle = "mot_00_01600", first = lines[0], again = lines[1] };
        static Cast Sayaka(params Say[][] lines) => new Cast { cid = 1032, name = "Sayaka", ja = "さやか", idle = "mot_00_00010", first = lines[0], again = lines[1] };
        static Cast Rurino(params Say[][] lines) => new Cast { cid = 1033, name = "Rurino", ja = "瑠璃乃", idle = "mot_00_00240", first = lines[0], again = lines[1] };
        static Cast Kosuzu(params Say[][] lines) => new Cast { cid = 1042, name = "Kosuzu", ja = "小鈴", idle = "mot_00_01621", first = lines[0], again = lines[1] };
        static Cast Hime(params Say[][] lines) => new Cast { cid = 1043, name = "Hime", ja = "姫芽", idle = "mot_00_30032", first = lines[0], again = lines[1] };
        static Cast Kozue(params Say[][] lines) => new Cast { cid = 1021, name = "Kozue", ja = "梢", idle = "mot_00_00010", first = lines[0], again = lines[1] };

        const string Egao = "NORMAL_EGAO", Nikkori = "NORMAL_NIKKORI", Hohoemi = "NORMAL_HOHOEMI", Tuujo = "NORMAL_TUUJO";
        const string Yaruki = "ADV_YARUKI", Komari = "ADV_KOMARIEGAO", Awateru = "ADV_AWATERU";

        public static readonly Host[] All =
        {
            // the lake's two by the outfield track's far end, where M10c's and M10d's discs stood, 5.7 m apart (more than
            // two talk ranges: CampusBootstrap.TalkDistance), facing back towards the campus
            new Host
            {
                place = FishParty.PlaceId, parent = CampusBootstrap.Campus, kind = CampusDoors.DoorKind.Outdoor,
                at = new Vector3(165.0f, -16.6f, -34.5f), offer = "Go fishing",
                primary = Rurino(new[]
                {
                    new Say(Egao, "あっ、ちょうどいいところに！　今ね、蓮ノ湖の桟橋まで釣りに行こうとしてたんだー。",
                        "Oh, perfect timing! I was just about to head down to the Lake Hasu pier to do some fishing."),
                    new Say(Yaruki, "けっこう大きな魚も釣れるらしいんだよ？　アタリが来たらタイミングよく引き上げるのがコツなんだって！",
                        "Word is there are some pretty big fish out there, too! The trick is timing your pull right when you get a bite."),
                    new Say(Nikkori, "ねぇねぇ、よかったらるりと一緒に釣り勝負しない？",
                        "Hey, wanna come fishing with me and see how much we can catch?"),
                }, new[]
                {
                    new Say(Egao, "もう一回、蓮ノ湖で釣りしよっか！　次はもっと大物狙っちゃうよ〜！",
                        "Ready for another round of fishing at Lake Hasu? Let's go for an even bigger catch this time!"),
                }),
                backup = Hime(new[]
                {
                    new Say(Egao, "おっ、おつかれっす！　ちょうど蓮ノ湖の桟橋で釣りしようと思ってたんすよ。",
                        "Oh, hey! I was just thinking of heading down to the Lake Hasu pier for a bit of fishing."),
                    new Say(Yaruki, "糸の張り具合を見ながら大物を釣り上げるのって、ちょっとゲームみたいでアツいんすよね！",
                        "Watching the line tension while reeling in a big catch feels kinda like a game—it gets pretty intense!"),
                    new Say(Nikkori, "よかったら一緒にどうっすか？　ハイスコア目指してガンガン釣るっすよ！",
                        "Wanna come along? Let's aim for a high score and reel 'em in!"),
                }, new[]
                {
                    new Say(Yaruki, "また蓮ノ湖で釣りするっすか？　次はレアな大物を狙うっすよ！",
                        "Going back for more fishing at Lake Hasu? Let's aim for a rare big one this time!"),
                }),
            },
            new Host
            {
                place = RaftParty.PlaceId, parent = CampusBootstrap.Campus, kind = CampusDoors.DoorKind.Outdoor,
                at = new Vector3(159.5f, -16.6f, -33.0f), offer = "Raft across the lake",
                primary = Kosuzu(new[]
                {
                    new Say(Yaruki, "あっ、いいところに来てくださいました！　今から、このいかだで蓮ノ湖の対岸まで渡ろうとしているんです！",
                        "Oh, you came at just the right time! I'm about to cross all the way to the far shore of Lake Hasu on this raft!"),
                    new Say(Komari, "でも、枝のオールでバランスを取りながら漕ぐのが思ったより大変で……うっかりするとひっくり返りそうなんです。",
                        "Paddling with a tree branch while keeping balance is tougher than I expected, though... one wrong move and it feels like I'll capsize."),
                    new Say(Egao, "もしよろしければ、私と一緒に蓮ノ湖を渡るのを手伝っていただけませんか？　ちぇすとー！",
                        "If you don't mind, could you help me raft across Lake Hasu? Chesto!"),
                }, new[]
                {
                    new Say(Yaruki, "もう一度いかだで蓮ノ湖に挑戦ですね！　今度こそ対岸まで一気に渡りきりましょう！",
                        "Taking on Lake Hasu by raft again? Let's make it all the way to the far shore this time!"),
                }),
                backup = Sayaka(new[]
                {
                    new Say(Hohoemi, "お疲れ様です。小鈴さんが用意したいかだで、蓮ノ湖の対岸を目指すところだったんです。",
                        "Hello there. I was just about to head for the far shore of Lake Hasu on the raft Kosuzu put together."),
                    new Say(Tuujo, "左右のバランスを崩さないように落ち着いて漕ぐのが大切ですね。無茶をすると枝も折れてしまいますし。",
                        "The key is to stay steady and keep your balance from side to side—push too hard and the branch will snap."),
                    new Say(Egao, "よろしければ、一緒に湖を渡ってみませんか？",
                        "Would you like to try crossing the lake together?"),
                }, new[]
                {
                    new Say(Hohoemi, "もう一度いかだで渡りますか？　今度はさらにいいタイムを目指しましょう。",
                        "Ready to cross by raft again? Let's aim for an even better time."),
                }),
            },
            // the club room's free floor on the right, where M10a's disc stood
            new Host
            {
                place = TeaParty.PlaceId, parent = CampusDoors.ClubDoor, kind = CampusDoors.DoorKind.Club,
                at = new Vector3(1.0f, 0, 0.2f), offer = "Make tea",
                primary = Kozue(new[]
                {
                    new Say(Hohoemi, "あら、ちょうどよかったわ。もうすぐみんなが部室に集まるから、お茶の支度をしていたところなの。",
                        "Oh, what good timing. Everyone will be gathering in the club room soon, so I was just getting the tea ready."),
                    new Say(Egao, "それぞれ好みの量があるから、こぼさないように気を付けながら丁寧に注いであげてね。",
                        "Everyone likes a slightly different amount in their cup, so be sure to pour carefully without letting it overflow."),
                    new Say(Hohoemi, "よければ、みんなにお茶を淹れるのを手伝ってくれるかしら？",
                        "Would you lend me a hand brewing tea for everyone?"),
                }, new[]
                {
                    new Say(Egao, "またお茶を淹れてくれるのね。さあ、みんなの分を美味しく準備しましょうか。",
                        "Ready to brew another round of tea? Let's prepare a lovely cup for everyone."),
                }),
            },
            // a step out from door10 into the dorm corridor, where M10b's disc stood
            new Host
            {
                place = BoxParty.PlaceId, parent = CampusHallway.Dorm, kind = CampusDoors.DoorKind.Dorm,
                leaf = "door10", offer = "Help Kaho move in",
                primary = Kaho(new[]
                {
                    new Say(Awateru, "うぅ〜、引っ越しの段ボールがこんなに届いちゃったよ……！　ひとりじゃとても運びきれない〜！",
                        "Uwah, so many moving boxes showed up...! There's no way I can carry all of these on my own!"),
                    new Say(Egao, "小さい箱と大きい箱を分けて、崩れないようにうまく積んでいきたいんだよね。",
                        "I want to sort the small boxes and the big double ones into separate stacks so nothing topples over."),
                    new Say(Nikkori, "ねぇ、よかったら私の部屋まで箱を運ぶの手伝ってくれる？",
                        "Hey, would you help me carry my boxes into my room?"),
                }, new[]
                {
                    new Say(Egao, "まだ段ボール残ってるんだー！　もう一回、一緒に運んでくれる？",
                        "There are still boxes left! Ready to help me carry another batch?"),
                }),
                backup = Sayaka(new[]
                {
                    new Say(Hohoemi, "あ、お疲れ様です。花帆さんの引っ越し荷物が廊下まで山積みになっていて、ちょうど片付けようとしていたところなんです。",
                        "Oh, hello. Kaho's moving boxes have piled up out here in the corridor, and I was just about to start bringing them in."),
                    new Say(Tuujo, "普通の箱と二段の箱をきちんと分けて積まないと、せっかく運んでも崩れてしまいますからね。",
                        "We'll need to keep the single boxes and double boxes sorted neatly, or the stacks will topple over."),
                    new Say(Egao, "もしお時間があれば、お部屋に運ぶのを手伝っていただけませんか？",
                        "If you have a moment, could you help me carry them into her room?"),
                }, new[]
                {
                    new Say(Hohoemi, "まだ荷物がありますね。もう一度、一緒に運び入れましょうか。",
                        "There are still more boxes to move. Shall we bring in another round together?"),
                }),
            },
        };

        /// <summary>The host of a minigame (its place id), or null.</summary>
        public static Host Of(string place) => All.FirstOrDefault(h => h.place == place);

        /// <summary>The hosts standing in a logical place ("38", "03", "dorm").</summary>
        public static IEnumerable<Host> In(string logicalPlace) => All.Where(h => h.parent == logicalPlace);

        /// <summary>Where each campus host stands, once she's been put on its floor (for Places' map: CampusDoors.In).</summary>
        public static readonly Dictionary<string, Vector3> Resolved = new Dictionary<string, Vector3>();

        /// <summary>The prompt by her: who and what ("Talk to Rurino · Go fishing").</summary>
        public static string Prompt(Host host, Cast cast) => $"Talk to {cast.name} · {host.offer}";

        /// <summary>
        /// Her talk: her first lines, or (`again`) her one-line invitation; each line hers (speaker 0), with her
        /// expression as its cue and no voice. Not from a story: no part or line for the reader.
        /// </summary>
        public static CampusTalks.Talk Talk(Cast cast, bool again) => new CampusTalks.Talk
        {
            part = -1, line = 0,
            lines = (again ? cast.again : cast.first).Select(s => new CampusTalks.Line
            {
                ja = s.ja, en = s.en, speaker = 0,
                cues = new Dictionary<int, CampusTalks.Cue> { [cast.cid] = new CampusTalks.Cue { emotion = s.emotion, shown = true } },
            }).ToList(),
        };

        /// <summary>Which hosts you've talked to in this walk (a minigame and who hosted it): the next talk with one is her invitation.</summary>
        public sealed class Visits
        {
            readonly HashSet<(string place, int cid)> met = new HashSet<(string, int)>();
            public bool Met(Host host, Cast cast) => met.Contains((host.place, cast.cid));
            public void Meet(Host host, Cast cast) => met.Add((host.place, cast.cid));
        }
    }
}
