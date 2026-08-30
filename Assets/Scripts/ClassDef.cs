using UnityEngine;

namespace TilesSkirmish
{
    /// <summary>
    /// One playable class, authored as an asset under Assets/Resources/Classes so balance can be
    /// tuned in the Inspector - including while the game is running - instead of recompiling.
    ///
    /// Every client resolves these from its own build, so two players only agree on the numbers if
    /// they are running the same build. Treat a change here as a version bump, not a hot fix.
    /// </summary>
    [CreateAssetMenu(fileName = "Class_", menuName = "TilesSkirmish/Class Definition")]
    public class ClassDef : ScriptableObject
    {
        [Tooltip("Which enum member this asset supplies. The lookup is keyed on this, not on file order.")]
        public UnitClass Id;

        [Header("Identity")]
        public string Name;
        [TextArea] public string Blurb;

        [Header("Combat")]
        public int MaxHp;
        public int MoveRange;
        public int AttackRange;
        public int AttackDamage;
        public int Vision;

        [Header("Skill")]
        public SkillKind Skill;
        public string SkillName;
        [TextArea] public string SkillText;
        public int SkillRange;
        public int SkillRadius;
        public int SkillDamage;
        public int SkillCooldown;

        [Header("Art")]
        [Tooltip("Portrait shown in the lobby picker, the HUD and the tile inspector.")]
        public Sprite Icon;

        [Tooltip("Hand-authored skill art from Assets/Art/Skills.")]
        public Sprite SkillIcon;

        [Tooltip("Board sprite per pose. Attack and Guard fall back to Idle when left empty.")]
        public Sprite IdlePose;
        public Sprite AttackPose;
        public Sprite GuardPose;

        [Tooltip("Authored but currently unread - unit rings colour by actor number, not by class.")]
        public Color Tint = Color.white;

        /// <summary>The board sprite for a pose, falling back to Idle so a gap never renders nothing.</summary>
        public Sprite SpriteFor(UnitPose pose)
        {
            Sprite chosen = pose == UnitPose.Attack ? AttackPose
                          : pose == UnitPose.Guard ? GuardPose
                          : IdlePose;

            return chosen != null ? chosen : IdlePose;
        }
    }
}
