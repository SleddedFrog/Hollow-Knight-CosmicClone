using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CosmicClone
{
    public enum CloneSpellType { None, Fireball, DiveImpact, Scream }

    public sealed class CloneSpellHandler : MonoBehaviour
    {
        private readonly List<GameObject> _effects = new List<GameObject>();
        private readonly List<bool> _effectPauseState = new List<bool>();
        private Component _spellFsm;
        private string _lastState;
        private bool _divePending;
        private bool _diveWasAirborne;
        private AudioClip _fireballClip;
        private AudioClip _quakeClip;
        private AudioClip _screamClip;
        private bool _clipsRead;
        private bool _fallbackClipsScanned;
        private bool _paused;
        private HeroController _configuredHero;

        internal void ConfigureHero(HeroController hero)
        {
            if (_configuredHero != hero)
            {
                _configuredHero = hero;
                _spellFsm = null;
                _clipsRead = false;
                _lastState = null;
            }
            if (_spellFsm == null) _spellFsm = FindSpellFsm(hero);
            if (_spellFsm != null && !_clipsRead) ReadSpellAudio(_spellFsm);
            FindFallbackClips();
        }

        internal void Capture(HeroController hero, ref PlayerSnapshot snapshot)
        {
            ConfigureHero(hero);
            snapshot.SpellType = CloneSpellType.None;
            snapshot.SpellJustStarted = false;
            string state = GetActiveSpellState(_spellFsm);
            bool stateChanged = !string.Equals(state, _lastState, StringComparison.Ordinal);
            string lower = state == null ? string.Empty : state.ToLowerInvariant();
            if (stateChanged)
            {
                if (lower.Contains("fireball"))
                {
                    snapshot.SpellType = CloneSpellType.Fireball;
                    snapshot.SpellJustStarted = true;
                    _divePending = false;
                }
                else if (lower.Contains("scream") || lower.Contains("wraith"))
                {
                    snapshot.SpellType = CloneSpellType.Scream;
                    snapshot.SpellJustStarted = true;
                    _divePending = false;
                }
                else if (lower.Contains("quake") || lower.Contains("dive") || lower.Contains("descending"))
                {
                    if (lower.Contains("land"))
                    {
                        snapshot.SpellType = CloneSpellType.DiveImpact;
                        snapshot.SpellJustStarted = true;
                        _divePending = false;
                    }
                    else
                    {
                        _divePending = true;
                        _diveWasAirborne = false;
                    }
                }
            }
            _lastState = state;

            if (_divePending)
            {
                bool onGround = ReadBoolean(hero.cState, "onGround") || ReadBoolean(hero.cState, "OnGround");
                if (!onGround) _diveWasAirborne = true;
                else if (_diveWasAirborne)
                {
                    snapshot.SpellType = CloneSpellType.DiveImpact;
                    snapshot.SpellJustStarted = true;
                    _divePending = false;
                    _diveWasAirborne = false;
                }
            }
        }

        internal void Replay(GameObject clone, tk2dSprite spriteTemplate, PlayerSnapshot snapshot,
            int damage, Color tint, float facing)
        {
            if (!snapshot.SpellJustStarted || snapshot.SpellType == CloneSpellType.None) return;
            AudioClip sound = snapshot.SpellType == CloneSpellType.Fireball ? _fireballClip :
                snapshot.SpellType == CloneSpellType.DiveImpact ? _quakeClip : _screamClip;
            if (sound != null) AudioSource.PlayClipAtPoint(sound, clone.transform.position, 0.75f);

            var go = new GameObject("CosmicCloneSpell_" + snapshot.SpellType);
            go.transform.SetParent(transform, true);
            go.transform.position = clone.transform.position;
            var visual = go.AddComponent<tk2dSprite>();
            if (spriteTemplate != null && spriteTemplate.Collection != null)
                visual.SetSprite(spriteTemplate.Collection, spriteTemplate.spriteId);
            visual.color = tint;

            var collider = go.AddComponent<BoxCollider2D>();
            collider.isTrigger = true;
            var body = go.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            var effect = go.AddComponent<CloneSpellEffect>();
            float lifetime;
            bool projectile = snapshot.SpellType == CloneSpellType.Fireball;
            Vector2 direction = new Vector2(facing < 0f ? -1f : 1f, 0f);
            switch (snapshot.SpellType)
            {
                case CloneSpellType.Fireball:
                    go.transform.position += new Vector3(0f, 0.25f, 0f);
                    go.transform.localScale = new Vector3(0.42f, 0.42f, 1f);
                    collider.size = new Vector2(0.55f, 0.45f);
                    lifetime = 2.5f;
                    effect.Initialize(clone.transform, damage, lifetime, true, direction, 12f);
                    break;
                case CloneSpellType.DiveImpact:
                    go.transform.localScale = new Vector3(1.7f, 0.55f, 1f);
                    collider.size = new Vector2(1.8f, 0.65f);
                    collider.offset = new Vector2(0f, -0.15f);
                    lifetime = 0.25f;
                    effect.Initialize(clone.transform, damage, lifetime, false, Vector2.zero, 0f);
                    break;
                default:
                    go.transform.position += new Vector3(0f, 0.9f, 0f);
                    go.transform.localScale = new Vector3(0.75f, 1.1f, 1f);
                    collider.size = new Vector2(1.2f, 1.8f);
                    lifetime = 0.35f;
                    effect.Initialize(clone.transform, damage, lifetime, false, Vector2.zero, 0f);
                    break;
            }

            var glowObject = new GameObject("ShadowGlow");
            glowObject.transform.SetParent(go.transform, false);
            glowObject.transform.localScale = new Vector3(1.4f, 1.4f, 1f);
            var glow = glowObject.AddComponent<tk2dSprite>();
            if (spriteTemplate != null && spriteTemplate.Collection != null)
                glow.SetSprite(spriteTemplate.Collection, spriteTemplate.spriteId);
            glow.color = new Color(tint.r, tint.g, tint.b, 0.28f);

            _effects.Add(go);
        }

        internal void SetPaused(bool paused)
        {
            if (_paused == paused) return;
            _paused = paused;
            if (paused)
            {
                _effectPauseState.Clear();
                for (int i = 0; i < _effects.Count; i++)
                {
                    var effect = _effects[i];
                    bool wasActive = effect != null && effect.activeSelf;
                    _effectPauseState.Add(wasActive);
                    if (wasActive) effect.SetActive(false);
                }
            }
            else
            {
                for (int i = 0; i < _effects.Count && i < _effectPauseState.Count; i++)
                    if (_effects[i] != null && _effectPauseState[i]) _effects[i].SetActive(true);
                _effectPauseState.Clear();
            }
        }

        internal void ClearEffects()
        {
            for (int i = 0; i < _effects.Count; i++)
                if (_effects[i] != null) UnityEngine.Object.Destroy(_effects[i]);
            _effects.Clear();
            _effectPauseState.Clear();
            _paused = false;
        }

        internal void ResetForRoomTransition()
        {
            ClearEffects();
            _spellFsm = null;
            _configuredHero = null;
            _clipsRead = false;
            _lastState = null;
            _divePending = false;
            _diveWasAirborne = false;
        }

        private void Update()
        {
            if (_paused) return;
            for (int i = _effects.Count - 1; i >= 0; i--)
                if (_effects[i] == null) _effects.RemoveAt(i);
        }

        private static Component FindSpellFsm(HeroController hero)
        {
            var components = hero.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                var component = components[i];
                if (component == null || component.GetType().Name != "PlayMakerFSM") continue;
                string name = ReadString(component, "FsmName");
                if (string.Equals(name, "Spell Control", StringComparison.OrdinalIgnoreCase)) return component;
            }
            return null;
        }

        private static string GetActiveSpellState(Component fsm)
        {
            if (fsm == null) return null;
            string state = ReadString(fsm, "ActiveStateName");
            if (!string.IsNullOrEmpty(state)) return state;
            var machine = ReadMember(fsm, "Fsm");
            state = ReadString(machine, "ActiveStateName");
            if (!string.IsNullOrEmpty(state)) return state;
            return ReadString(ReadMember(machine, "ActiveState"), "Name");
        }

        private void ReadSpellAudio(Component fsm)
        {
            _clipsRead = true;
            object machine = ReadMember(fsm, "Fsm");
            var states = ReadMember(machine, "States") as Array;
            if (states == null) states = ReadMember(fsm, "FsmStates") as Array;
            if (states == null) return;

            for (int i = 0; i < states.Length; i++)
            {
                object state = states.GetValue(i);
                string name = ReadString(state, "Name");
                if (string.IsNullOrEmpty(name)) continue;
                string lower = name.ToLowerInvariant();
                var actions = ReadMember(state, "Actions") as Array;
                if (actions == null) continue;
                for (int actionIndex = 0; actionIndex < actions.Length; actionIndex++)
                {
                    object action = actions.GetValue(actionIndex);
                    string actionName = action == null ? string.Empty : action.GetType().Name;
                    if (!actionName.Contains("AudioPlay") && !actionName.Contains("AudioPlayerOneShotSingle")) continue;
                    AudioClip clip = ExtractAudioClip(action);
                    if (clip == null) continue;
                    if (lower.Contains("fireball")) _fireballClip = clip;
                    else if (lower.Contains("quake land")) _quakeClip = clip;
                    else if (lower.Contains("scream end")) _screamClip = clip;
                }
            }
        }

        private void FindFallbackClips()
        {
            if (_fallbackClipsScanned) return;
            _fallbackClipsScanned = true;
            var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
            if (_fireballClip == null) _fireballClip = FindClip(clips, "fireball");
            if (_quakeClip == null) _quakeClip = FindClip(clips, "quake");
            if (_screamClip == null) _screamClip = FindClip(clips, "scream");
        }

        private static AudioClip ExtractAudioClip(object action)
        {
            if (action == null) return null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var fields = action.GetType().GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
            {
                string name = fields[i].Name.ToLowerInvariant();
                if (name.IndexOf("audio", StringComparison.Ordinal) < 0 && name.IndexOf("clip", StringComparison.Ordinal) < 0) continue;
                object value = fields[i].GetValue(action);
                var clip = ResolveClip(value);
                if (clip != null) return clip;
            }
            var properties = action.GetType().GetProperties(flags);
            for (int i = 0; i < properties.Length; i++)
            {
                string name = properties[i].Name.ToLowerInvariant();
                if (name.IndexOf("audio", StringComparison.Ordinal) < 0 && name.IndexOf("clip", StringComparison.Ordinal) < 0) continue;
                object value;
                try { value = properties[i].GetValue(action, null); }
                catch { continue; }
                var clip = ResolveClip(value);
                if (clip != null) return clip;
            }
            return null;
        }

        private static AudioClip ResolveClip(object value)
        {
            if (value is AudioClip) return (AudioClip)value;
            if (value == null) return null;
            var nested = ReadMember(value, "Value") ?? ReadMember(value, "value");
            if (nested is AudioClip) return (AudioClip)nested;
            if (nested is string) return FindClip(Resources.FindObjectsOfTypeAll<AudioClip>(), (string)nested);
            if (value is string) return FindClip(Resources.FindObjectsOfTypeAll<AudioClip>(), (string)value);
            return null;
        }

        private static AudioClip FindClip(AudioClip[] clips, string namePart)
        {
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return clips[i];
            return null;
        }

        private static string ReadString(object target, string member)
        {
            object value = ReadMember(target, member);
            if (value == null) return null;
            string text = value as string;
            if (text != null) return text;
            object name = ReadMember(value, "Name");
            return name as string;
        }

        private static bool ReadBoolean(object target, string member)
        {
            object value = ReadMember(target, member);
            return value is bool && (bool)value;
        }

        private static object ReadMember(object target, string name)
        {
            if (target == null) return null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = target.GetType();
            var property = type.GetProperty(name, flags);
            if (property != null) return property.GetValue(target, null);
            var field = type.GetField(name, flags);
            return field == null ? null : field.GetValue(target);
        }
    }

    public sealed class CloneSpellEffect : MonoBehaviour
    {
        private Transform _owner;
        private int _damage;
        private float _expiresAt;
        private bool _projectile;
        private bool _hitHero;
        private readonly HashSet<HealthManager> _hitEnemiesThisAttack = new HashSet<HealthManager>();
        private Vector2 _direction;
        private float _speed;

        internal void Initialize(Transform owner, int damage, float lifetime,
            bool projectile, Vector2 direction, float speed)
        {
            _owner = owner;
            _damage = damage;
            _expiresAt = Time.time + lifetime;
            _projectile = projectile;
            _direction = direction;
            _speed = speed;
        }

        private void Update()
        {
            if (_projectile) transform.position += (Vector3)(_direction * (_speed * Time.deltaTime));
            if (Time.time >= _expiresAt) UnityEngine.Object.Destroy(gameObject);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            TryHitTarget(other);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            if (!_projectile) TryHitTarget(other);
        }

        private void TryHitTarget(Collider2D other)
        {
            if (other == null || (_owner != null && (other.transform == _owner || other.transform.IsChildOf(_owner)))) return;
            var hero = HeroController.instance;
            if (hero != null && other.gameObject == hero.gameObject)
            {
                if (!_hitHero && !hero.cState.invulnerable && hero.parryInvulnTimer <= 0f)
                {
                    _hitHero = true;
                    hero.TakeDamage(gameObject, GlobalEnums.CollisionSide.other, _damage, 1);
                }
                if (_projectile) UnityEngine.Object.Destroy(gameObject);
            }
            else
            {
                var health = other.GetComponentInParent<HealthManager>();
                if (health != null && _hitEnemiesThisAttack.Add(health))
                    CloneEnemyCombat.Apply(gameObject, health, _damage, AttackTypes.Spell);
                if (_projectile) UnityEngine.Object.Destroy(gameObject);
            }
        }
    }
}
