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

        /// <summary>Names of extra states to screenshot after the main capture (null = none).</summary>
        public virtual string[] Variants => null;

        /// <summary>Puts the scene into extra state <paramref name="index"/> of <see cref="Variants"/>.</summary>
        public virtual void ShowVariant(int index) { }
    }
}
