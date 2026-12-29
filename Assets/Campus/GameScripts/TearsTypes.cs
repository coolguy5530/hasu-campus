using UnityEngine;

namespace SchoolTears
{
    /// <summary>The game's SchoolTears.CryLevel (5.1.0 dump.cs TypeDefIndex 1695): TearsHandler's store (1–2) and flow (3–5) levels.</summary>
    public enum CryLevel
    {
        Level0 = 0,
        Level1 = 1,
        Level2 = 2,
        Level3 = 3,
        Level4 = 4,
        Level5 = 5,
    }

    /// <summary>
    /// What the walk reads of a tears prefab's SchoolTears.TearsSettings (#128). The game's TearsSettings and
    /// TearsController are in its Assembly-CSharp, not Core, so their stubs are too (Assets/Campus/GameScriptsAssemblyCSharp,
    /// a folder without an asmdef), and HasuCampus, which can't reference Assembly-CSharp, finds them through this.
    /// </summary>
    public interface ITearsSettings
    {
        Animator TearsAnimator { get; }
        /// <summary>TearsSettings.GetAutoCrySetting: the Flow_* triggers a flow level fires at random (none: empty).</summary>
        string[] GetAutoCrySetting(CryLevel cryLevel);
    }
}
