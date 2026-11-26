using System;
using Fusion;
using UnityEngine;
using ColorFun.Player;
using ColorFun.Grid;

namespace ColorFun.PowerUps
{
    /// <summary>
    /// Orbe flotante de power-up recolectable en el mapa sincronizado en red.
    /// </summary>
    public class PowerUpOrbNetworked : NetworkBehaviour
    {
        [Header("Settings")]
        [SerializeField] private PowerUpType powerUpType = PowerUpType.IndustrialBlower;
        [SerializeField] private int defaultCharges = 2;
        [SerializeField] private float bobbingSpeed = 2.5f;
        [SerializeField] private float bobbingHeight = 0.25f;
        [SerializeField] private float rotationSpeed = 90f;
        [SerializeField] private MeshRenderer orbRenderer;

        [Header("VFX & SFX")]
        [SerializeField] private GameObject collectVfx;

        [Networked] public NetworkBool IsCollected { get; set; }

        private Vector3 _basePosition;
        private MaterialPropertyBlock _propBlock;
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorProp = Shader.PropertyToID("_EmissionColor");

        private void Awake()
        {
            if (orbRenderer == null) orbRenderer = GetComponentInChildren<MeshRenderer>();
            _basePosition = transform.position;
            _propBlock = new MaterialPropertyBlock();
            UpdateOrbVisualColor();
        }

        public void Initialize(PowerUpType type, Vector3 spawnPos)
        {
            powerUpType = type;
            _basePosition = spawnPos;
            transform.position = spawnPos;
            IsCollected = false;
            UpdateOrbVisualColor();
        }

        public override void Render()
        {
            if (IsCollected)
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                return;
            }

            if (!gameObject.activeSelf) gameObject.SetActive(true);

            // Animación flotante
            float yOffset = Mathf.Sin(Time.time * bobbingSpeed) * bobbingHeight;
            transform.position = _basePosition + Vector3.up * (yOffset + 0.8f);
            transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (IsCollected) return;

            var player = other.GetComponentInParent<PlayerNetworkController>();
            if (player != null && player.IsAlive)
            {
                if (Object.HasStateAuthority)
                {
                    IsCollected = true;
                    player.AssignPowerUp(powerUpType, defaultCharges);

                    if (collectVfx != null)
                    {
                        Instantiate(collectVfx, transform.position, Quaternion.identity);
                    }
                }
            }
        }

        private void UpdateOrbVisualColor()
        {
            if (orbRenderer == null) return;
            TileColorType paletteColor = powerUpType switch
            {
                PowerUpType.IndustrialBlower => TileColorType.Blue,
                PowerUpType.SlimeBomb => TileColorType.Green,
                PowerUpType.TileOverrideHack => TileColorType.Purple,
                PowerUpType.RepulsorMagnet => TileColorType.Red,
                PowerUpType.SpeedFruit => TileColorType.Yellow,
                PowerUpType.SlowdownCannon => TileColorType.Orange,
                PowerUpType.GiantBounceHammer => TileColorType.Red,
                PowerUpType.DisplacementLaser => TileColorType.Blue,
                _ => TileColorType.Cyan
            };
            Color orbColor = paletteColor.ToColor();

            orbRenderer.GetPropertyBlock(_propBlock);
            _propBlock.SetColor(BaseColorProp, orbColor);
            _propBlock.SetColor(EmissionColorProp, orbColor * 2.0f);
            orbRenderer.SetPropertyBlock(_propBlock);
        }
    }
}
