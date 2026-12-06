// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using UnityEngine;
using UnityEngine.InputSystem;

namespace Sonority.Demos
{
    /// <summary>
    /// WASD movement on a CharacterController (Shift runs, Space jumps) with a follow camera at a fixed
    /// angle. An "ears" child carrying the AudioListener is kept at the player's position facing the camera's
    /// yaw, so left/right on screen is left/right in the headphones.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMover : MonoBehaviour
    {
        [SerializeField] private Camera followCamera;
        [SerializeField] private Transform ears;
        [SerializeField] private Vector3 cameraOffset = new Vector3(0f, 21f, -15f);
        [SerializeField] private float walkSpeed = 4.5f;
        [SerializeField] private float runSpeed = 8.5f;
        [SerializeField] private float jumpSpeed = 6f;
        [SerializeField] private Transform visual;

        private CharacterController _cc;
        private float _vy;
        private Vector3 _camVel;

        /// <summary>Disable keyboard control (e.g. while typing).</summary>
        public bool InputEnabled { get; set; } = true;

        /// <summary>Automatic movement direction used when no key is pressed (auto-pilot / attract mode).</summary>
        public Vector2 AutoMove { get; set; }

        /// <summary>True while Shift is held (running).</summary>
        public bool Running { get; private set; }

        /// <summary>Horizontal speed in m/s.</summary>
        public float Speed { get; private set; }

        private void Awake() => _cc = GetComponent<CharacterController>();

        /// <summary>Moves the player instantly (and snaps the camera).</summary>
        public void Teleport(Vector3 position)
        {
            if (_cc == null) _cc = GetComponent<CharacterController>();
            _cc.enabled = false;
            transform.position = position;
            _cc.enabled = true;
            if (followCamera != null) followCamera.transform.position = position + cameraOffset;
        }

        private void Start()
        {
            if (followCamera != null) followCamera.transform.position = transform.position + cameraOffset;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            var move = Vector2.zero;
            var jump = false;
            Running = false;
            if (kb != null && InputEnabled)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;
                Running = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jump = kb.spaceKey.wasPressedThisFrame;
            }
            if (move == Vector2.zero) move = AutoMove;
            if (move.sqrMagnitude > 1f) move.Normalize();

            var yaw = followCamera != null ? followCamera.transform.eulerAngles.y : 0f;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var dir = rot * new Vector3(move.x, 0f, move.y);
            var speed = Running ? runSpeed : walkSpeed;

            if (_cc.isGrounded)
            {
                _vy = -1f;
                if (jump) _vy = jumpSpeed;
            }
            else _vy -= 18f * Time.deltaTime;

            var before = transform.position;
            _cc.Move((dir * speed + Vector3.up * _vy) * Time.deltaTime);
            var delta = transform.position - before;
            delta.y = 0f;
            Speed = Time.deltaTime > 0f ? delta.magnitude / Time.deltaTime : 0f;

            if (visual != null && dir.sqrMagnitude > 0.01f)
                visual.rotation = Quaternion.Slerp(visual.rotation, Quaternion.LookRotation(dir), 1f - Mathf.Exp(-Time.deltaTime * 12f));
        }

        private void LateUpdate()
        {
            if (followCamera != null)
            {
                var target = transform.position + cameraOffset;
                var cam = followCamera.transform;
                cam.position = Vector3.SmoothDamp(cam.position, target, ref _camVel, 0.25f);
                cam.rotation = Quaternion.LookRotation(transform.position + Vector3.up * 0.5f - target);
            }
            if (ears != null)
            {
                ears.position = transform.position + Vector3.up * 1f;
                var yaw = followCamera != null ? followCamera.transform.eulerAngles.y : 0f;
                ears.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }
    }
}
