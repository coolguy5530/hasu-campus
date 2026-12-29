using System;
using System.Linq;
using UnityEngine;

namespace SchoolTears
{
    /// <summary>
    /// The game's SchoolTears.TearsSettings (Assembly-CSharp, 5.1.0 dump.cs TypeDefIndex 1705), its serialized fields only,
    /// so the copy on a tears prefab (3d_tears_&lt;id&gt;) binds here instead of loading as a missing script (#128). This folder
    /// has no asmdef, so it compiles into Assembly-CSharp, the assembly the prefab's MonoScript names. What drives the
    /// prefab is HasuCampus.StoryTears, which reads this through ITearsSettings (in Core).
    /// </summary>
    public class TearsSettings : MonoBehaviour, ITearsSettings
    {
        /// <summary>TearsSettings.AutoCrySetting (TypeDefIndex 1703): a flow level's Flow_* triggers.</summary>
        [Serializable]
        public class AutoCrySetting
        {
            [SerializeField] CryLevel cryLevel;
            [SerializeField] string[] controlParameters;

            public CryLevel CryLevel => cryLevel;
            public string[] ControlParameters => controlParameters;
        }

        [SerializeField] Animator tearsAnimator;
        [SerializeField] GameObject[] visibleTargets;
        [SerializeField] AutoCrySetting[] autoCrySettings;

        public Animator TearsAnimator => tearsAnimator;
        public GameObject[] VisibleTargets => visibleTargets;

        public string[] GetAutoCrySetting(CryLevel cryLevel) =>
            autoCrySettings?.FirstOrDefault(s => s.CryLevel == cryLevel)?.ControlParameters ?? new string[0];
    }
}
