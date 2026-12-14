// Assets/Scripts/Magic/SoulLinkTether.cs
using System;
using System.Collections.Generic;
using UnityEngine;
using Combat;
using Combat.Common;

namespace Magic
{
    /// <summary>
    /// Связывающая нить между двумя боевыми сущностями (ICombatEntity2D).
    /// Передаёт любой урон и отталкивание (включая лаунчеры и прямой урон)
    /// от одной связанной цели ко второй без бесконечной рекурсии.
    /// </summary>
    [DisallowMultipleComponent]
    public class SoulLinkTether : MonoBehaviour
    {
        public static readonly List<SoulLinkTether> ActiveTethers = new List<SoulLinkTether>();
        private static bool _isPropagating;

        private const int SegmentCount = 18;

        private ICombatEntity2D _targetA;
        private ICombatEntity2D _targetB;
        private Collider2D _colA;
        private Collider2D _colB;
        private float _duration;
        private float _elapsed;

        private LineRenderer _outerLine;
        private LineRenderer _innerLine;
        private MaterialPropertyBlock _outerMpb;
        private MaterialPropertyBlock _innerMpb;
        private MagicSpectralMirrorAura _auraA;
        private MagicSpectralMirrorAura _auraB;

        private Transform _pulseOrb;
        private SpriteRenderer _pulseOrbSr;
        private float _pulseTimer;
        private float _pulseDuration = 0.26f;
        private bool _pulseFromAToB = true;
        private float _lastFloatingTextTime = -10f;
        private bool _isTearingDown;

        private static Sprite _orbSprite;

        private static readonly Color OuterBaseColor = new Color(0.92f, 0.20f, 0.72f, 0.55f);
        private static readonly Color InnerBaseColor = new Color(1.00f, 0.90f, 1.00f, 0.96f);
        private static readonly Color FlashColor = new Color(1.00f, 0.94f, 0.60f, 1.00f);

        public ICombatEntity2D TargetA => _targetA;
        public ICombatEntity2D TargetB => _targetB;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveTethers.Clear();
            _isPropagating = false;
        }

        public static SoulLinkTether Create(ICombatEntity2D first, ICombatEntity2D second, float duration, int maxActiveLinks = 1)
        {
            if (first == null || second == null || ReferenceEquals(first, second)) return null;
            if (first.IsDead || second.IsDead) return null;

            // Предотвращаем дубликат связи между той же парой
            for (int i = ActiveTethers.Count - 1; i >= 0; i--)
            {
                SoulLinkTether existing = ActiveTethers[i];
                if (existing == null)
                {
                    ActiveTethers.RemoveAt(i);
                    continue;
                }

                if (existing.ContainsPair(first, second))
                {
                    existing.RefreshDuration(duration);
                    existing.TriggerTransferPulse(true);
                    return existing;
                }
            }

            if (maxActiveLinks > 0)
            {
                while (ActiveTethers.Count >= maxActiveLinks)
                {
                    SoulLinkTether oldest = ActiveTethers[0];
                    if (oldest != null)
                    {
                        oldest.BreakLink();
                    }
                    else
                    {
                        ActiveTethers.RemoveAt(0);
                    }
                }
            }

            var go = new GameObject("SoulLinkTether");
            var tether = go.AddComponent<SoulLinkTether>();
            tether.Initialize(first, second, duration);
            return tether;
        }

        public bool ContainsEntity(ICombatEntity2D entity)
        {
            if (entity == null) return false;
            return ReferenceEquals(_targetA, entity) || ReferenceEquals(_targetB, entity);
        }

        public bool ContainsPair(ICombatEntity2D a, ICombatEntity2D b)
        {
            return (ReferenceEquals(_targetA, a) && ReferenceEquals(_targetB, b)) ||
                   (ReferenceEquals(_targetA, b) && ReferenceEquals(_targetB, a));
        }

        public void RefreshDuration(float duration)
        {
            _duration = duration;
            _elapsed = 0f;
        }

        private void Initialize(ICombatEntity2D first, ICombatEntity2D second, float duration)
        {
            _targetA = first;
            _targetB = second;
            _duration = duration;
            _elapsed = 0f;

            _colA = first.gameObject != null ? first.gameObject.GetComponent<Collider2D>() : null;
            _colB = second.gameObject != null ? second.gameObject.GetComponent<Collider2D>() : null;

            EnsureAssets();
            BuildVisuals();

            if (!ActiveTethers.Contains(this))
            {
                ActiveTethers.Add(this);
            }

            UpdateVisualGeometry(0f);
        }

        private void OnDestroy()
        {
            _isTearingDown = true;
            ActiveTethers.Remove(this);
        }

        public void BreakLink(bool playFeedback = false)
        {
            if (playFeedback && !_isTearingDown && Application.isPlaying)
            {
                Vector3 posA = _targetA != null && _targetA.gameObject != null ? GetEntityCenter(_targetA, _colA) : Vector3.zero;
                Vector3 posB = _targetB != null && _targetB.gameObject != null ? GetEntityCenter(_targetB, _colB) : posA;
                Vector3 mid = (posA + posB) * 0.5f;
                if (mid != Vector3.zero)
                {
                    MagicFeedbackVfx.PlaySoulLinkBreak();
                    MagicFeedbackVfx.SpawnDynamicLightFlash(mid, new Color(0.84f, 0.56f, 1f, 1f), 2.8f, 0.9f, 0.18f);
                    MagicFeedbackVfx.SpawnBurstParticles(mid, new Color(0.84f, 0.56f, 1f, 0.72f), 6, 1.2f, 3.2f, 0.34f, 0.11f, 120);
                    CombatFloatingText.Spawn(mid + Vector3.up * 0.9f, "СВЯЗЬ РАЗОРВАНА", new Color(0.82f, 0.55f, 0.95f, 1f), 0.85f, 0.7f, 0.068f, 34);
                }
            }

            ActiveTethers.Remove(this);
            if (gameObject != null)
            {
                Destroy(gameObject);
            }
        }

        public void TriggerConnectEcho()
        {
            if (_auraA != null) _auraA.TriggerEchoFlash(-1f);
            if (_auraB != null) _auraB.TriggerEchoFlash(1f);
        }

        public void TriggerTransferPulse(bool fromAToB)
        {
            _pulseTimer = _pulseDuration;
            _pulseFromAToB = fromAToB;
            MagicSpectralMirrorAura receiver = fromAToB ? _auraB : _auraA;
            if (receiver != null)
            {
                receiver.TriggerEchoFlash(fromAToB ? 1f : -1f);
            }
        }

        private void Update()
        {
            if (!IsTargetValid(_targetA) || !IsTargetValid(_targetB))
            {
                BreakLink(playFeedback: true);
                return;
            }

            if (_duration > 0f)
            {
                _elapsed += Time.deltaTime;
                if (_elapsed >= _duration)
                {
                    BreakLink(playFeedback: true);
                    return;
                }
            }

            if (_pulseTimer > 0f)
            {
                _pulseTimer = Mathf.Max(0f, _pulseTimer - Time.deltaTime);
            }
        }

        private void LateUpdate()
        {
            if (!IsTargetValid(_targetA) || !IsTargetValid(_targetB)) return;
            UpdateVisualGeometry(Time.time);
        }

        private void UpdateVisualGeometry(float time)
        {
            Vector3 posA = _auraA != null ? _auraA.MirrorCenter : GetEntityCenter(_targetA, _colA);
            Vector3 posB = _auraB != null ? _auraB.MirrorCenter : GetEntityCenter(_targetB, _colB);

            float flash01 = _pulseDuration > 0.001f ? Mathf.Clamp01(_pulseTimer / _pulseDuration) : 0f;
            float remaining = _duration > 0f ? (_duration - _elapsed) : 99f;
            bool nearExpiry = _duration > 0f && remaining < 2.0f;
            float fadeOut01 = (_duration > 0f && remaining < 1.2f)
                ? Mathf.Clamp01(remaining / 1.2f)
                : 1f;
            float expiryBlink = nearExpiry ? (0.58f + 0.42f * Mathf.Sin(time * 18f)) : 1f;

            Vector3 delta = posB - posA;
            float dist = delta.magnitude;
            Vector3 dir = dist > 0.001f ? delta / dist : Vector3.right;
            Vector3 perp = new Vector3(-dir.y, dir.x, 0f);

            float waveFreq = nearExpiry ? 14f : 8f;
            float waveAmp = Mathf.Lerp(0.035f, 0.10f, flash01) * Mathf.Clamp01(dist * 0.35f);
            for (int i = 0; i < SegmentCount; i++)
            {
                float t = i / (float)(SegmentCount - 1);
                float env = Mathf.Sin(t * Mathf.PI);
                float wave = Mathf.Sin(t * 10f - time * waveFreq) * waveAmp * env;
                Vector3 pt = Vector3.Lerp(posA, posB, t) + perp * wave;
                pt.z = 0f;
                _outerLine.SetPosition(i, pt);
                _innerLine.SetPosition(i, pt);
            }

            Color outerCol = Color.Lerp(OuterBaseColor, FlashColor, flash01 * 0.75f);
            outerCol.a *= 0.34f * fadeOut01 * expiryBlink;
            _outerLine.startColor = outerCol;
            _outerLine.endColor = outerCol;
            float outerW = Mathf.Lerp(0.08f, 0.14f, flash01);
            _outerLine.startWidth = outerW;
            _outerLine.endWidth = outerW;

            if (_outerMpb == null) _outerMpb = new MaterialPropertyBlock();
            _outerLine.GetPropertyBlock(_outerMpb);
            _outerMpb.SetColor("_CoreColor", Color.Lerp(new Color(0.85f, 0.92f, 1f, 1f), FlashColor, flash01));
            _outerMpb.SetColor("_EdgeColor", Color.Lerp(OuterBaseColor, FlashColor, flash01 * 0.5f));
            _outerMpb.SetFloat("_Tension", 0.25f + flash01 * 0.65f);
            float pulseShaderPos = flash01 > 0.01f ? (_pulseFromAToB ? (1f - flash01) : flash01) : -1f;
            _outerMpb.SetFloat("_PulsePos", pulseShaderPos);
            _outerMpb.SetFloat("_PulseWidth", 0.16f);
            _outerMpb.SetFloat("_UnscaledTime", time);
            _outerLine.SetPropertyBlock(_outerMpb);

            Color innerCol = Color.Lerp(InnerBaseColor, FlashColor, flash01 * 0.85f);
            innerCol.a *= fadeOut01 * expiryBlink;
            _innerLine.startColor = innerCol;
            _innerLine.endColor = innerCol;
            float innerW = Mathf.Lerp(0.028f, 0.055f, flash01);
            _innerLine.startWidth = innerW;
            _innerLine.endWidth = innerW;

            if (_innerMpb == null) _innerMpb = new MaterialPropertyBlock();
            _innerLine.GetPropertyBlock(_innerMpb);
            _innerMpb.SetColor("_CoreColor", Color.white);
            _innerMpb.SetColor("_EdgeColor", Color.Lerp(InnerBaseColor, FlashColor, flash01));
            _innerMpb.SetFloat("_Tension", 0.45f + flash01 * 0.55f);
            _innerMpb.SetFloat("_PulsePos", pulseShaderPos);
            _innerMpb.SetFloat("_PulseWidth", 0.14f);
            _innerMpb.SetFloat("_UnscaledTime", time);
            _innerLine.SetPropertyBlock(_innerMpb);

            float auraIntensity = fadeOut01 * expiryBlink * (0.85f + 0.15f * flash01);
            Color primaryCol = new Color(0.60f, 0.88f, 1.00f, 0.72f);
            Color accentCol = new Color(0.84f, 0.52f, 1.00f, 0.88f);
            if (_auraA != null)
            {
                _auraA.SetPalette(primaryCol, accentCol, auraIntensity, 1.0f + flash01 * 0.4f);
            }
            if (_auraB != null)
            {
                _auraB.SetPalette(primaryCol, accentCol, auraIntensity, 1.0f + flash01 * 0.4f);
            }

            UpdatePulseOrb(_pulseOrb, _pulseOrbSr, posA, posB, flash01, fadeOut01, 0f);
        }

        private void UpdatePulseOrb(Transform orb, SpriteRenderer orbSr, Vector3 posA, Vector3 posB, float flash01, float fadeOut01, float lag)
        {
            if (orb == null || orbSr == null) return;
            float rawProgress = 1f - flash01 - lag;
            if (flash01 > 0.01f && rawProgress >= 0f && rawProgress <= 1f)
            {
                orb.gameObject.SetActive(true);
                Vector3 orbPos = _pulseFromAToB
                    ? Vector3.Lerp(posA, posB, rawProgress)
                    : Vector3.Lerp(posB, posA, rawProgress);
                orbPos.z = 0f;
                orb.position = orbPos;
                float orbScale = Mathf.Lerp(0.24f, 0.14f, rawProgress);
                orb.localScale = new Vector3(orbScale, orbScale, 1f);
                Color oc = FlashColor;
                oc.a = flash01 * fadeOut01 * (lag > 0.01f ? 0.8f : 1f);
                orbSr.color = oc;
            }
            else
            {
                orb.gameObject.SetActive(false);
            }
        }

        private void BuildVisuals()
        {
            _outerLine = CreateLineChild("OuterGlowLine", 115, 0.08f, OuterBaseColor);
            _innerLine = CreateLineChild("InnerCoreLine", 117, 0.028f, InnerBaseColor);
            _outerMpb = new MaterialPropertyBlock();
            _innerMpb = new MaterialPropertyBlock();

            Color primaryCol = new Color(0.60f, 0.88f, 1.00f, 0.72f);
            Color accentCol = new Color(0.84f, 0.52f, 1.00f, 0.88f);
            _auraA = MagicSpectralMirrorAura.CreatePersistent(_targetA, _targetB, transform, primaryCol, accentCol, 110, useUnscaledTime: false, lightIntensityMult: 0.50f);
            _auraB = MagicSpectralMirrorAura.CreatePersistent(_targetB, _targetA, transform, primaryCol, accentCol, 110, useUnscaledTime: false, lightIntensityMult: 0.50f);

            Material glowMat = MagicFeedbackVfx.GetGlowParticleMaterial();
            var orbObj = new GameObject("PulseOrb");
            orbObj.transform.SetParent(transform, false);
            _pulseOrb = orbObj.transform;
            _pulseOrbSr = orbObj.AddComponent<SpriteRenderer>();
            _pulseOrbSr.sharedMaterial = glowMat;
            _pulseOrbSr.sprite = _orbSprite;
            _pulseOrbSr.color = FlashColor;
            _pulseOrbSr.sortingOrder = 118;
            orbObj.SetActive(false);
        }

        private LineRenderer CreateLineChild(string childName, int sortingOrder, float width, Color color)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = SegmentCount;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.sharedMaterial = MagicFeedbackVfx.GetEnergyThreadMaterial();
            lr.startColor = color;
            lr.endColor = color;
            lr.sortingOrder = sortingOrder;
            lr.numCapVertices = 4;
            lr.numCornerVertices = 4;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        public static void PropagateStun(EnemyAIController2D source, float duration)
        {
            if (!source || duration <= 0f || ActiveTethers.Count == 0) return;

            var visited = new HashSet<ICombatEntity2D> { source };
            var pending = new Queue<ICombatEntity2D>();
            pending.Enqueue(source);
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                foreach (var tether in ActiveTethers)
                {
                    if (!tether || !tether.ContainsEntity(current)) continue;
                    bool fromA = ReferenceEquals(tether._targetA, current);
                    var partner = fromA ? tether._targetB : tether._targetA;
                    if (!IsTargetValid(partner) || !visited.Add(partner)) continue;

                    tether.TriggerTransferPulse(fromA);
                    if (partner is EnemyAIController2D enemy) enemy.ReceiveLinkedStun(duration);
                    pending.Enqueue(partner);
                }
            }
        }

        public static void PropagateHit(
            ICombatEntity2D source,
            AttackConfig attack,
            CombatZone hitZone,
            Vector2 knockbackDirection,
            Vector2 preVel,
            Vector2 postVel,
            bool wasLaunched,
            Vector2 explicitKnockbackImpulse = default)
        {
            if (_isPropagating || source == null || ActiveTethers.Count == 0) return;

            _isPropagating = true;
            try
            {
                for (int i = ActiveTethers.Count - 1; i >= 0; i--)
                {
                    SoulLinkTether tether = ActiveTethers[i];
                    if (tether == null || !tether.ContainsEntity(source)) continue;

                    bool sourceIsA = ReferenceEquals(tether._targetA, source);
                    ICombatEntity2D partner = sourceIsA ? tether._targetB : tether._targetA;
                    if (!IsTargetValid(partner)) continue;

                    tether.TriggerTransferPulse(sourceIsA);
                    Vector3 partnerCenter = GetEntityCenter(partner, sourceIsA ? tether._colB : tether._colA);

                    partner.TakeHit(attack, hitZone, partnerCenter, knockbackDirection);

                    if (!partner.IsDead)
                    {
                        TransferKnockbackOrLaunch(partner, attack, knockbackDirection, preVel, postVel, wasLaunched, explicitKnockbackImpulse);
                    }

                    MagicFeedbackVfx.PlaySoulLinkTransfer();
                    MagicFeedbackVfx.SpawnDynamicLightFlash(partnerCenter, new Color(0.95f, 0.75f, 1f, 1f), 2.8f, 1.0f, 0.16f);

                    float dmgVal = attack != null ? attack.damage : 0f;
                    if (dmgVal >= 15f || wasLaunched || (postVel - preVel).sqrMagnitude >= 4f)
                    {
                        MagicFeedbackVfx.ShakeCamera(0.02f, 0.05f);
                    }

                    tether.SpawnThrottledLinkText(partnerCenter + Vector3.up * 0.9f, dmgVal);
                }
            }
            finally
            {
                _isPropagating = false;
            }
        }

        public static void PropagateDirectDamage(ICombatEntity2D source, float damage, Vector2 knockbackDirection)
        {
            if (_isPropagating || source == null || ActiveTethers.Count == 0) return;
            if (damage <= 0f && knockbackDirection.sqrMagnitude <= 0.01f) return;

            _isPropagating = true;
            try
            {
                for (int i = ActiveTethers.Count - 1; i >= 0; i--)
                {
                    SoulLinkTether tether = ActiveTethers[i];
                    if (tether == null || !tether.ContainsEntity(source)) continue;

                    bool sourceIsA = ReferenceEquals(tether._targetA, source);
                    ICombatEntity2D partner = sourceIsA ? tether._targetB : tether._targetA;
                    if (!IsTargetValid(partner)) continue;

                    tether.TriggerTransferPulse(sourceIsA);

                    if (partner is EnemyAIController2D enemyPartner)
                    {
                        enemyPartner.TakeDirectDamage(damage, knockbackDirection);
                        if (!enemyPartner.IsDead && knockbackDirection.sqrMagnitude > 0.5f)
                        {
                            enemyPartner.ApplySoulLinkKnockback(knockbackDirection, 0.24f);
                        }
                    }
                    else if (partner is CombatDummy2D dummyPartner)
                    {
                        dummyPartner.TakeDirectDamage(damage, knockbackDirection);
                    }

                    Vector3 partnerCenter = GetEntityCenter(partner, sourceIsA ? tether._colB : tether._colA);
                    MagicFeedbackVfx.PlaySoulLinkTransfer();
                    MagicFeedbackVfx.SpawnDynamicLightFlash(partnerCenter, new Color(0.95f, 0.75f, 1f, 1f), 2.8f, 1.0f, 0.16f);
                    if (damage >= 15f || knockbackDirection.sqrMagnitude >= 4f)
                    {
                        MagicFeedbackVfx.ShakeCamera(0.02f, 0.05f);
                    }

                    tether.SpawnThrottledLinkText(partnerCenter + Vector3.up * 0.9f, damage);
                }
            }
            finally
            {
                _isPropagating = false;
            }
        }

        private static void TransferKnockbackOrLaunch(
            ICombatEntity2D partner,
            AttackConfig attack,
            Vector2 knockbackDirection,
            Vector2 preVel,
            Vector2 postVel,
            bool wasLaunched,
            Vector2 explicitKnockbackImpulse)
        {
            if (wasLaunched && partner.AirJuggle != null && !partner.AirJuggle.IsAirborne)
            {
                partner.AirJuggle.Launch(postVel);
                return;
            }

            Vector2 deltaVel = postVel - preVel;
            Vector2 transferVel = Vector2.zero;

            if (deltaVel.sqrMagnitude >= 1.0f)
            {
                transferVel = postVel;
            }
            else if (explicitKnockbackImpulse.sqrMagnitude > 0.25f)
            {
                transferVel = explicitKnockbackImpulse;
            }
            else if (attack != null && attack.knockbackForce.sqrMagnitude > 0.25f)
            {
                float dirX = Mathf.Abs(knockbackDirection.x) > 0.01f ? Mathf.Sign(knockbackDirection.x) : 1f;
                transferVel = new Vector2(dirX * attack.knockbackForce.x, attack.knockbackForce.y);
            }

            if (transferVel.sqrMagnitude <= 0.25f) return;

            if (partner is EnemyAIController2D enemyPartner)
            {
                enemyPartner.ApplySoulLinkKnockback(transferVel, 0.24f);
            }
            else if (partner.Rigidbody != null)
            {
                partner.Rigidbody.linearVelocity = transferVel;
            }
        }

        private void SpawnThrottledLinkText(Vector3 pos, float damageAmount = 0f)
        {
            if (Time.unscaledTime - _lastFloatingTextTime < 0.35f) return;
            _lastFloatingTextTime = Time.unscaledTime;
            string label = damageAmount >= 1f ? $"⚡ -{damageAmount:F0}" : "⚡ СВЯЗЬ";
            CombatFloatingText.Spawn(pos, label, new Color(0.95f, 0.45f, 1f, 1f), 0.7f, 0.65f, 0.068f, 36);
        }

        private static bool IsTargetValid(ICombatEntity2D entity)
        {
            if (entity == null || entity.gameObject == null) return false;
            if (!entity.gameObject.activeInHierarchy) return false;
            return !entity.IsDead;
        }

        public static Vector3 GetEntityCenter(ICombatEntity2D entity, Collider2D cachedCol = null)
        {
            if (entity == null || entity.gameObject == null) return Vector3.zero;
            Collider2D col = cachedCol != null ? cachedCol : entity.gameObject.GetComponent<Collider2D>();
            if (col != null)
            {
                Vector3 c = col.bounds.center;
                return new Vector3(c.x, c.y, 0f);
            }
            Vector3 p = entity.transform.position;
            return new Vector3(p.x, p.y, 0f);
        }

        private static void EnsureAssets()
        {
            if (_orbSprite == null) _orbSprite = MagicFeedbackVfx.GetSoftOrbSprite();
        }
    }
}
