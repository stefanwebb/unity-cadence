// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Events;
using UnityEngine;

namespace Sonority.Demos
{
    /// <summary>The player touched an enemy: a battle starts (a MusicEventMap turns this into the Battle state + a stinger).</summary>
    public struct EnemyEngaged : IEvent
    {
        /// <summary>Where.</summary>
        public Vector3 Position;
        /// <summary>Enemy index.</summary>
        public int Enemy;
    }

    /// <summary>The battle is over (won, or the player escaped).</summary>
    public struct BattleEnded : IEvent
    {
        /// <summary>True if the enemy was defeated (plays the victory fanfare).</summary>
        public bool Victory;
    }

    /// <summary>The player picked up an item.</summary>
    public struct ItemFound : IEvent
    {
        /// <summary>Where.</summary>
        public Vector3 Position;
        /// <summary>True for a secret (plays a different stinger).</summary>
        public bool Secret;
    }
}
