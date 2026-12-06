// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;

namespace Sonority.Demos
{
    /// <summary>
    /// Base class for scene controllers that can drive themselves for automated smoke tests and
    /// screenshots (the play-mode test calls <see cref="Step"/> every half second).
    /// </summary>
    public abstract class DemoAutoPilot : MonoBehaviour
    {
        /// <summary>Performs scripted step <paramref name="step"/> (0, 1, 2, ...).</summary>
        public virtual void Step(int step) { }
    }
}
