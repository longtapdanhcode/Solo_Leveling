// Implements: production/polish-tasks.md T3.2 (sound effect pool must not stack one clip many times in the same instant).

using System.Collections.Generic;
using MicroArena.Gameplay.Config;

namespace MicroArena.Gameplay.Audio
{
    /// <summary>
    /// Pure rule: a sound may play again only after its minimum interval. Time is passed in, so it is unit-testable and
    /// independent of the frame rate.
    /// </summary>
    public sealed class SfxLimiter
    {
        private readonly Dictionary<SfxId, float> _lastPlayed = new Dictionary<SfxId, float>();

        /// <summary>
        /// True if <paramref name="id"/> may play at <paramref name="now"/> (seconds); records the play when it may.
        /// </summary>
        public bool TryConsume(SfxId id, float now, float minInterval)
        {
            if (_lastPlayed.TryGetValue(id, out float last) && now - last < minInterval)
            {
                return false;
            }
            _lastPlayed[id] = now;
            return true;
        }

        /// <summary>Forgets every recorded play (new run).</summary>
        public void Clear() => _lastPlayed.Clear();
    }
}
