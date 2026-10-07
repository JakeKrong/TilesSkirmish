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

        [Tooltip("Board sprite per pose. Attack and Guard fall back to Idle when left empty, and " +
                 "Cast falls back to Attack - so a class with nothing thrown from the hand needs " +
                 "no fourth drawing.")]
        public Sprite IdlePose;
        public Sprite AttackPose;
        public Sprite GuardPose;
        public Sprite CastPose;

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
                    return "Every attack sweeps the three tiles facing the target, striking each for "
                           + Ink.Loud(Ink.Bad, AttackDamage.ToString()) + ".";
                default:
                    return string.Empty;
            }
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

        /// <summary>
        /// How much harder, in percent, this class's blow lands out of hiding - its Vanish skill's
        /// <see cref="SkillDef.Ambush"/>, or 0 for a class that cannot hide or gains nothing by it.
        /// Asked of the class because the blow is not the skill: the hiding was cast turns ago, and
        /// what is being struck is a plain attack.
        /// </summary>
        public int AmbushPercent
        {
            get
            {
                for (int slot = 0; slot < ClassLibrary.MaxSkills; slot++)
                {
                    SkillDef skill = SkillAt(slot);
                    if (skill != null && skill.Kind == SkillKind.Vanish && skill.Ambush > 0) return skill.Ambush;
                }
                return 0;
            }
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
        /// Whether this class's attack still catches a fighter who walks out from under it - the
        /// parting blow. A fact about reach rather than a field to tick, like
        /// <see cref="AttackCue"/>: a sword follows someone turning away and an arrow does not,
        /// whoever is holding it. See MatchController.PartingBlow.
        /// </summary>
        public bool CatchesRetreat { get { return AttackRange <= 1; } }

        /// <summary>
        /// The attack row's line about the parting blow, or empty for a class without one.
        /// <paramref name="percent"/> is the match's own knob, handed in because a class asset
        /// does not hold it. Worded here for the reason <see cref="PassiveText"/> is: it is a
        /// real rule, and the sheet should quote the figure the resolver will deal.
        /// </summary>
        public string PartingClause(int percent)
        {
            int caught = ClassLibrary.PartingDamage(AttackDamage, percent);
            if (!CatchesRetreat || caught <= 0) return string.Empty;

            return "A foe who walks out from under it is still caught, for "
                   + Ink.Loud(Ink.Bad, caught.ToString()) + ".";
        }

        /// <summary>The attack's damage when struck from hiding, rounded as the resolver rounds it.</summary>
        public int AmbushDamage
        {
            get { return Mathf.RoundToInt(AttackDamage * (100 + AmbushPercent) / 100f); }
        }

        /// <summary>
        /// The board sprite for a pose, falling back so a gap never renders nothing. Cast falls to
        /// Attack rather than straight to Idle: a class throwing something with no art for it
        /// should look like it is doing *something*, and standing idle mid-blow reads as a bug.
        /// </summary>
        public Sprite SpriteFor(UnitPose pose)
        {
            Sprite chosen = pose == UnitPose.Attack ? AttackPose
                          : pose == UnitPose.Guard ? GuardPose
                          : pose == UnitPose.Cast ? (CastPose != null ? CastPose : AttackPose)
                          : IdlePose;

            return chosen != null ? chosen : IdlePose;
        }
    }
}
