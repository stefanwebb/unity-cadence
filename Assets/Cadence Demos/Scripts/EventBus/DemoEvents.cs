// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Events;
using StefanWebb.Cadence.Events;
using UnityEngine;

namespace Cadence.Demos
{
    /// <summary>The ball picked up a coin (raised by the arena mini game).</summary>
    public struct CoinCollected : IEvent, IPositionalEvent
    {
        /// <summary>Where the coin was.</summary>
        public Vector3 Where;
        /// <summary>Score value (10 = coin, 50 = gem).</summary>
        public int Value;
        /// <summary>Coins collected in quick succession (0 = first).</summary>
        public int Combo;
        /// <inheritdoc />
        public Vector3 Position => Where;
    }

    /// <summary>
    /// The ball hit an enemy. Members read by designer filters are properties: the struct holds a string, so
    /// reading plain fields through reflection-free accessors would box it.
    /// </summary>
    public struct EnemyHit : IEvent, IPositionalEvent
    {
        /// <summary>Where the hit happened.</summary>
        public Vector3 Position { get; set; }
        /// <summary>Damage dealt (10–99). Designer filters pick light or heavy hit sounds by this value.</summary>
        public int Damage { get; set; }
        /// <summary>The enemy's name.</summary>
        public string Enemy { get; set; }
        /// <summary>True if this hit defeated the enemy.</summary>
        public bool Defeated { get; set; }
    }

    /// <summary>A door in the arena opened or closed.</summary>
    public struct DoorOpened : IEvent
    {
        /// <summary>Door position.</summary>
        public Vector3 Position;
        /// <summary>Door name.</summary>
        public string Door;
        /// <summary>True when opening, false when closing.</summary>
        public bool Open;
    }

    /// <summary>The ball jumped.</summary>
    public struct PlayerJumped : IEvent
    {
        /// <summary>Take-off position.</summary>
        public Vector3 Position;
        /// <summary>Jump height in metres.</summary>
        public float Height;
    }

    /// <summary>The ball grabbed a power-up orb.</summary>
    public struct PowerUpCollected : IEvent
    {
        /// <summary>Where.</summary>
        public Vector3 Position;
        /// <summary>Seconds of boosted speed.</summary>
        public float Duration;
    }
}
