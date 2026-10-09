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

        [Tooltip("Who wins a tile two fighters both step into. Higher takes it; equal and neither " +
                 "does. Nothing else reads it - it is not a damage or carry stat.")]
        public int Strength;

        [Header("Skills")]
        [Tooltip("Up to ClassLibrary.MaxSkills active skills, in order. The order bar shows a " +
                 "button per filled slot, so slot 0 is the class's signature skill.")]
        public SkillDef[] Skills;

        [Tooltip("An always-on rule. Unlike the rows below this is real mechanics, so the character " +
                 "sheet writes its description from the enum rather than from authored text.")]
        public PassiveKind Passive;

        [Header("Abilities")]
        [Tooltip("Extra rows for the lobby's character sheet - passives, second skills, anything the " +
                 "numbers above cannot say on their own. Do NOT author the basic attack or the skill " +
                 "here: those two rows are generated from the Combat and Skill fields, so they can " +
                 "never disagree with what the game actually does. The sheet shows four rows at most.")]
        public AbilityDef[] ExtraAbilities;

        [Header("Art")]
        [Tooltip("Portrait shown in the lobby picker, the HUD and the tile inspector.")]
        public Sprite Icon;

        [Tooltip("Art for the passive's row on the character sheet. Falls back to a generic glyph.")]
        public Sprite PassiveIcon;

        [Tooltip("The Attack order's glyph for this class: its weapon, as a flat white shape the " +
                 "UI tints. Shown on the order bar, on the sheet's Attack row and over the tile " +
                 "being aimed at. Leave empty for the sword.")]
        public Sprite AttackIcon;

        [Tooltip("Board sprite per pose. Attack and Guard fall back to Idle when left empty, " +
                 "Cast falls back to Attack and Parry to Guard - so a class with nothing thrown " +
                 "from the hand, or no guard that answers a blow, needs no drawing for it.")]
        public Sprite IdlePose;
        public Sprite AttackPose;
        public Sprite GuardPose;
        public Sprite CastPose;
        public Sprite ParryPose;

        [Tooltip("What this class throws: drawn for its ranged basic attack and for a skill it " +
                 "hurls across the ground. Leave empty for an arrow. A field rather than a test on " +
                 "the class in the view, so a second spellcaster is an Inspector change.")]
        public Sprite Projectile;

        [Tooltip("Tint for the projectile above. Ignored while Projectile is empty.")]
        public Color ProjectileTint = Color.white;

        [Tooltip("What the basic attack sounds like. Auto is a blade at melee range and an arrow " +
                 "beyond it - set it when that guess is wrong, as for a staff.")]
        public SoundCue AttackSound;

        /// <summary>The basic attack's sound - <see cref="AttackSound"/>, or a guess from its range when that is Auto.</summary>
        public SoundCue AttackCue
        {
            get
            {
                if (AttackSound != SoundCue.Auto) return AttackSound;
                return AttackRange <= 1 ? SoundCue.Blade : SoundCue.Arrow;
            }
        }

        [Tooltip("Authored but currently unread - unit rings colour by actor number, not by class.")]
        public Color Tint = Color.white;

        /// <summary>The passive's name, or empty for a class without one.</summary>
        public string PassiveName
        {
            get
            {
                switch (Passive)
                {
                    case PassiveKind.None: return string.Empty;
                    case PassiveKind.Cleave: return "Sword Cleave";
                    default: return Passive.ToString();
                }
            }
        }

        /// <summary>
        /// What the passive does, written from the enum and this class's own numbers rather than
        /// authored on the asset. A passive is a real rule, so its description comes from the thing
        /// that implements it - and it lives here, not on a screen, because the lobby's sheet and
        /// the battle's unit panel both describe it and must say the same thing.
        /// </summary>
        public string PassiveText()
        {
            switch (Passive)
            {
                case PassiveKind.Cleave:
                    return "Attacks strike a "
                           + Ink.Loud(Ink.Warn, "<link=\"shape:" + Glossary.Sweep + ":1\"><u>sweep</u></link>")
                           + " of three tiles for " + Ink.Loud(Ink.Bad, AttackDamage.ToString()) + " each.";
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// The basic attack's two figures, as every skill gives its own. One place for it because
        /// the sheet and the guide's roster both show it.
        /// </summary>
        public string AttackSummary(string separator = "   ")
        {
            return Glossary.Stat(Glossary.Damage, Ink.Bad, AttackDamage.ToString()) + separator
                   + SkillDef.ReachStat(AttackRange);
        }

        /// <summary>How many skill slots this class actually fills.</summary>
        public int SkillCount
        {
            get
            {
                if (Skills == null) return 0;
                int n = 0;
                while (n < Skills.Length && n < ClassLibrary.MaxSkills
                       && Skills[n] != null && !string.IsNullOrEmpty(Skills[n].Name)) n++;
                return n;
            }
        }

        /// <summary>
        /// The skill in a slot, or null. Everything that reads a skill goes through here rather
        /// than indexing Skills directly, so a half-authored asset renders as "no skill" instead of
        /// throwing in the middle of a turn resolution.
        /// </summary>
        public SkillDef SkillAt(int slot)
        {
            if (Skills == null || slot < 0 || slot >= Skills.Length || slot >= ClassLibrary.MaxSkills)
                return null;

            SkillDef skill = Skills[slot];
            return skill != null && !string.IsNullOrEmpty(skill.Name) ? skill : null;
        }

        /// <summary>What this class's guard turns back on an adjacent attacker - its SelfGuard skill's <see cref="SkillDef.Riposte"/>, or 0.</summary>
        public int RiposteDamage
        {
            get
            {
                for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++)
                {
                    SkillDef skill = SkillAt(slot);
                    if (skill != null && skill.Kind == SkillKind.SelfGuard && skill.Riposte > 0) return skill.Riposte;
                }
                return 0;
            }
        }

        /// <summary>
        /// The board sprite for a pose, falling back so a gap never renders nothing. Cast falls to
        /// Attack rather than straight to Idle: a class throwing something with no art for it
        /// should look like it is doing *something*, and standing idle mid-blow reads as a bug.
        /// Parry falls to Guard for the same reason from the other side: the guard is still up.
        /// </summary>
        public Sprite SpriteFor(UnitPose pose)
        {
            Sprite chosen = pose == UnitPose.Attack ? AttackPose
                          : pose == UnitPose.Guard ? GuardPose
                          : pose == UnitPose.Cast ? (CastPose != null ? CastPose : AttackPose)
                          : pose == UnitPose.Parry ? (ParryPose != null ? ParryPose : GuardPose)
                          : IdlePose;

            return chosen != null ? chosen : IdlePose;
        }
    }
}
