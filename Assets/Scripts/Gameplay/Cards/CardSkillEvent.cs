// Implements: production/polish-tasks.md T3 (sound for card skills). Raised by CardEffectRunner.OnSkillTriggered.

namespace MicroArena.Gameplay.Cards
{
    /// <summary>A card skill going off, for listeners such as audio. Order is stable: append new values at the end.</summary>
    public enum CardSkillEvent
    {
        /// <summary>A slash added burn stacks (Thiêu Đốt).</summary>
        BurnApplied,
        /// <summary>The combo finisher released chain lightning.</summary>
        ChainLightning,
        /// <summary>A kill healed Kaelen (Huyết Xoáy).</summary>
        BloodDrain,
        /// <summary>A dash called a meteor; it lands after the configured delay.</summary>
        MeteorCast,
        /// <summary>A meteor landed.</summary>
        MeteorImpact,
        /// <summary>A dash left a hologram decoy.</summary>
        DecoyPlaced,
    }
}
