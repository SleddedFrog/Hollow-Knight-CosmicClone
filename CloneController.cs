using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CosmicClone
{
    public enum CloneSlashType { None, Slash, AltSlash, UpSlash, DownSlash, WallSlash }

    public struct PlayerSnapshot
    {
        public Vector3 Position;
        public Vector3 LocalScale;
        public string AnimationClipName;
        public int AnimationFrame;
        public float Timestamp;
        public CloneSlashType SlashType;
        public bool SlashJustStarted;
        public string SlashAnimationClipName;
        public bool IsGrounded;
        public CloneSpellType SpellType;
        public bool SpellJustStarted;
    }

    public sealed class CloneController : MonoBehaviour
    {
        private sealed class CloneSlash
        {
            public GameObject Object;
            public tk2dSprite Sprite;
            public tk2dSpriteAnimator Animator;
            public MeshRenderer Renderer;
            public PolygonCollider2D Collider;
            public CloneDamageTrigger Damage;
            public AudioSource Audio;
            public float ActiveUntil;
        }

        private sealed class CloneActor
        {
            public GameObject Object;
            public tk2dSprite Sprite;
            public tk2dSpriteAnimator Animator;
            public BoxCollider2D BodyCollider;
            public CloneDamageTrigger Damage;
            public AudioSource Hum;
            public AudioSource Footsteps;
            public ParticleSystem ShadowParticles;
            public readonly Dictionary<CloneSlashType, CloneSlash> Slashes = new Dictionary<CloneSlashType, CloneSlash>();
            public PlayerSnapshot LastSnapshot;
            public bool HasSnapshot;
            public bool WasVisibleBeforePause;
            public bool WasHumPlayingBeforePause;
            public CloneSlashType LastSlashType;
            public float LastSlashEventTimestamp = -1f;
            public float LastSpellTimestamp = -1f;
            public float NextFootstepTime;
        }

        private struct SlashEvent
        {
            public float Timestamp;
            public CloneSlashType Type;
            public string ClipName;
        }

        private const int MaximumClones = 5;
        private static readonly string[] AttackObjectNames = { "Slash", "AltSlash", "UpSlash", "DownSlash", "WallSlash" };
        private static readonly CloneSlashType[] AttackSlashTypes =
            { CloneSlashType.Slash, CloneSlashType.AltSlash, CloneSlashType.UpSlash, CloneSlashType.DownSlash, CloneSlashType.WallSlash };
        private static CloneController _current;
        private readonly List<PlayerSnapshot> _history = new List<PlayerSnapshot>();
        private readonly List<SlashEvent> _slashEvents = new List<SlashEvent>();
        private readonly List<CloneActor> _clones = new List<CloneActor>();
        private readonly bool[] _wasSlashingByDirection = new bool[AttackObjectNames.Length];
        private CloneSpellHandler _spellHandler;
        private PolygonCollider2D _heroDownSlash;
        private AudioClip _pogoClip;
        private AudioClip _spawnClip;
        private AudioClip _humClip;
        private AudioClip _runFootstepClip;
        private AudioClip _walkFootstepClip;
        private AudioClip _landingClip;
        private Material _particleMaterial;
        private bool _sourceConfigured;
        private bool _waitingForInitialBenchLeave;
        private bool isInitialSaveLoad;
        private bool _allowNoBenchFallback;
        private bool sawPlayerAtBench;
        private bool _benchWaitScenePending;
        private float _benchWaitStartedAt;
        private bool _pauseHidden;
        private bool _previousPauseState;
        private bool _pendingSceneWarning;
        private bool _pogoTriggeredThisSwing;
        private float _firstRecordedTimestamp = float.NaN;
        private int _lastSceneHandle = -1;

        internal static CloneController Current { get { return _current; } }

        private void Awake()
        {
            _current = this;
            _particleMaterial = FindParticleMaterial();
            for (int i = 0; i < MaximumClones; i++) CreateClone(i);
            _spellHandler = gameObject.AddComponent<CloneSpellHandler>();
            FindCloneAudio(null);
            FindPogoClip(null);
            On.NailSlash.StartSlash += OnNailSlashStart;
        }

        private void OnDestroy()
        {
            On.NailSlash.StartSlash -= OnNailSlashStart;
            if (_current == this) _current = null;
        }

        private void CreateClone(int index)
        {
            var go = new GameObject("CosmicCloneEntity_" + index);
            go.transform.SetParent(transform, false);
            var sprite = go.AddComponent<tk2dSprite>();
            var animator = go.AddComponent<tk2dSpriteAnimator>();
            var bodyCollider = go.AddComponent<BoxCollider2D>();
            bodyCollider.isTrigger = true;
            bodyCollider.size = new Vector2(0.55f, 0.9f);
            var body = go.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            var damage = go.AddComponent<CloneDamageTrigger>();
            damage.Initialize(bodyCollider);
            var hum = go.AddComponent<AudioSource>();
            hum.loop = true;
            hum.volume = 0.25f;
            hum.pitch = 0.82f;
            hum.spatialBlend = 0.7f;
            var footsteps = go.AddComponent<AudioSource>();
            footsteps.playOnAwake = false;
            footsteps.spatialBlend = 0.7f;
            var particleObject = new GameObject("CosmicCloneShadowAura");
            particleObject.transform.SetParent(go.transform, false);
            var particles = particleObject.AddComponent<ParticleSystem>();
            ConfigureParticles(particles, _particleMaterial, GetTint(CosmicCloneMod.Settings.Color, index));
            go.SetActive(false);
            _clones.Add(new CloneActor
            {
                Object = go,
                Sprite = sprite,
                Animator = animator,
                BodyCollider = bodyCollider,
                Damage = damage,
                Hum = hum,
                Footsteps = footsteps,
                ShadowParticles = particles
            });
        }

        private static Material FindParticleMaterial()
        {
            var materials = Resources.FindObjectsOfTypeAll<Material>();
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                if (materials[i].name.IndexOf("Sprites-Default", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    materials[i].name.IndexOf("Default-Particle", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var particleMaterial = new Material(materials[i]);
                    particleMaterial.name = "CosmicCloneShadowParticleMaterial";
                    if (particleMaterial.HasProperty("_MainTex")) particleMaterial.mainTexture = CreateParticleTexture();
                    return particleMaterial;
                }
            }

            // Some Hollow Knight scenes do not load a reusable particle material.
            // Build one from an available Unity shader so runtime-created systems render.
            Shader shader = Shader.Find("Particles/Standard Unlit") ??
                Shader.Find("Legacy Shaders/Particles/Alpha Blended") ??
                Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
            if (shader == null) return null;
            var fallback = new Material(shader);
            fallback.name = "CosmicCloneShadowParticleMaterial";
            if (fallback.HasProperty("_MainTex")) fallback.mainTexture = CreateParticleTexture();
            return fallback;
        }

        private static Texture2D CreateParticleTexture()
        {
            const int size = 16;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "CosmicCloneSoftParticle";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - size * 0.5f) / (size * 0.5f);
                float dy = (y + 0.5f - size * 0.5f) / (size * 0.5f);
                float alpha = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static bool ReadBooleanMember(object target, string memberName)
        {
            if (target == null) return false;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var type = target.GetType();
            var field = type.GetField(memberName, flags);
            if (field != null && field.FieldType == typeof(bool)) return (bool)field.GetValue(target);
            var property = type.GetProperty(memberName, flags);
            if (property != null && property.PropertyType == typeof(bool))
            {
                try { return (bool)property.GetValue(target, null); }
                catch { return false; }
            }
            return false;
        }

        private static void ConfigureParticles(ParticleSystem particles, Material material, Color tint)
        {
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.14f, 0.3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.13f, 0.22f);
            main.startColor = tint;
            main.maxParticles = 180;

            var emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            var shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;
            var colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(tint, 0f), new GradientColorKey(tint, 1f) },
                new[] { new GradientAlphaKey(tint.a, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            if (renderer != null)
            {
                if (material != null) renderer.sharedMaterial = material;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.enabled = true;
                renderer.sortingOrder = 20;
            }
        }

        private static void SetParticleTint(ParticleSystem particles, Color tint)
        {
            if (particles == null) return;
            var main = particles.main;
            main.startColor = tint;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(tint, 0f), new GradientColorKey(tint, 1f) },
                new[] { new GradientAlphaKey(tint.a, 0f), new GradientAlphaKey(0f, 1f) });
            var colorOverLifetime = particles.colorOverLifetime;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);
        }

        private static bool IsDashAnimation(string clipName)
        {
            return !string.IsNullOrEmpty(clipName) && clipName.IndexOf("Dash", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void PlayFootstep(CloneActor actor, PlayerSnapshot snapshot)
        {
            if (!snapshot.IsGrounded || string.IsNullOrEmpty(snapshot.AnimationClipName)) return;
            bool running = snapshot.AnimationClipName.IndexOf("Run", StringComparison.OrdinalIgnoreCase) >= 0;
            bool walking = snapshot.AnimationClipName.IndexOf("Walk", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!running && !walking) return;
            float interval = running ? 0.26f : 0.38f;
            if (Time.time < actor.NextFootstepTime) return;
            AudioClip clip = running ? _runFootstepClip : _walkFootstepClip;
            if (clip == null) clip = _runFootstepClip ?? _walkFootstepClip;
            if (clip != null)
            {
                actor.Footsteps.pitch = UnityEngine.Random.Range(0.85f, 0.95f);
                actor.Footsteps.PlayOneShot(clip, 0.45f);
            }
            actor.NextFootstepTime = Time.time + interval;
        }

        internal void BeginInitialBenchWait(bool allowNoBenchFallback)
        {
            isInitialSaveLoad = true;
            _waitingForInitialBenchLeave = true;
            _allowNoBenchFallback = allowNoBenchFallback;
            sawPlayerAtBench = false;
            _benchWaitScenePending = true;
            ClearHistory();
            HideAll();
        }

        internal void HandleHeroUpdate(HeroController hero)
        {
            if (!_waitingForInitialBenchLeave || !isInitialSaveLoad || hero == null || PlayerData.instance == null) return;
            if (_benchWaitScenePending)
            {
                _benchWaitStartedAt = Time.time;
                _benchWaitScenePending = false;
            }
            bool atBench = PlayerData.instance.atBench;
            if (atBench) sawPlayerAtBench = true;
            else if (_allowNoBenchFallback && !sawPlayerAtBench && Time.time - _benchWaitStartedAt >= 0.5f)
                sawPlayerAtBench = true;
            if (!sawPlayerAtBench || atBench || !hero.acceptingInput) return;
            _waitingForInitialBenchLeave = false;
            isInitialSaveLoad = false;
            _allowNoBenchFallback = false;
            ClearHistory();
            _firstRecordedTimestamp = Time.time;
        }

        private void Update()
        {
            CheckSceneAndPause();
        }

        private void FixedUpdate()
        {
            CheckSceneAndPause();
            var game = GameManager.instance;
            if (!CosmicCloneMod.Settings.ModEnabled || (game != null && game.isPaused)) return;
            var hero = HeroController.instance;
            if (hero == null) return;
            if (_waitingForInitialBenchLeave)
            {
                HandleHeroUpdate(hero);
                if (_waitingForInitialBenchLeave) return;
            }

            if (!_sourceConfigured) ConfigureClones(hero);
            FindCloneAudio(hero);
            if (!_sourceConfigured) return;
            var heroAnimator = hero.GetComponent<tk2dSpriteAnimator>();
            if (heroAnimator == null) return;

            float now = Time.time;
            CloneSlashType slashType = PollSlashStates(hero, now, out bool slashStarted);
            if (_history.Count == 0) _firstRecordedTimestamp = now;
            var clip = heroAnimator.CurrentClip;
            var snapshot = new PlayerSnapshot
            {
                Position = hero.transform.position,
                LocalScale = hero.transform.localScale,
                AnimationClipName = clip == null ? null : clip.name,
                AnimationFrame = heroAnimator.CurrentFrame,
                Timestamp = now,
                SlashType = slashType,
                SlashJustStarted = slashStarted,
                SlashAnimationClipName = GetCurrentSlashClip(hero, slashType),
                IsGrounded = ReadBooleanMember(hero.cState, "onGround") || ReadBooleanMember(hero.cState, "OnGround")
            };
            if (_spellHandler != null) _spellHandler.Capture(hero, ref snapshot);
            _history.Add(snapshot);
            TrimHistory(now, CosmicCloneMod.Settings);
            AdvanceClones(now, CosmicCloneMod.Settings);
            CheckPlayerPogo(hero);
        }

        private void CheckSceneAndPause()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (_lastSceneHandle != scene.handle)
            {
                _lastSceneHandle = scene.handle;
                ResetForRoomTransition();
            }

            var game = GameManager.instance;
            bool paused = game != null && game.isPaused;
            if (paused)
            {
                if (!_pauseHidden) HideForPause();
                _previousPauseState = true;
                return;
            }

            if (_pauseHidden) RestoreAfterPause();
            if (_previousPauseState)
            {
                _previousPauseState = false;
                CosmicCloneMod.ShowHealingWarningIfNeeded();
            }
            if (_pendingSceneWarning && HeroController.instance != null)
            {
                _pendingSceneWarning = false;
                CosmicCloneMod.ShowHealingWarningIfNeeded();
            }
            if (!CosmicCloneMod.Settings.ModEnabled)
            {
                HideAllAndClear();
                if (_spellHandler != null) _spellHandler.ClearEffects();
            }
        }

        private void HideForPause()
        {
            _pauseHidden = true;
            for (int i = 0; i < _clones.Count; i++)
            {
                var actor = _clones[i];
                actor.WasVisibleBeforePause = actor.Object.activeSelf;
                actor.WasHumPlayingBeforePause = actor.Hum.isPlaying;
                if (actor.Hum.isPlaying) actor.Hum.Pause();
                if (actor.ShadowParticles != null) actor.ShadowParticles.Pause(true);
                actor.Object.SetActive(false);
            }
            if (_spellHandler != null) _spellHandler.SetPaused(true);
        }

        private void RestoreAfterPause()
        {
            _pauseHidden = false;
            for (int i = 0; i < _clones.Count; i++)
            {
                var actor = _clones[i];
                if (actor.WasVisibleBeforePause)
                {
                    actor.Object.SetActive(true);
                    if (actor.ShadowParticles != null) actor.ShadowParticles.Play(true);
                }
                if (actor.WasVisibleBeforePause && actor.WasHumPlayingBeforePause && actor.Hum.clip != null)
                    actor.Hum.UnPause();
                actor.WasVisibleBeforePause = false;
                actor.WasHumPlayingBeforePause = false;
            }
            if (_spellHandler != null) _spellHandler.SetPaused(false);
        }

        private void ConfigureClones(HeroController hero)
        {
            var sourceSprite = hero.GetComponent<tk2dSprite>();
            var sourceAnimator = hero.GetComponent<tk2dSpriteAnimator>();
            if (sourceSprite == null || sourceAnimator == null || sourceSprite.Collection == null || sourceAnimator.Library == null)
                return;
            var attacks = hero.transform.Find("Attacks");
            if (attacks == null) return;
            FindCloneAudio(hero);
            ExtractHeroFootsteps(hero);

            var bodyCollider = hero.GetComponent<BoxCollider2D>();
            for (int i = 0; i < _clones.Count; i++)
            {
                var actor = _clones[i];
                actor.Sprite.SetSprite(sourceSprite.Collection, sourceSprite.spriteId);
                actor.Animator.Library = sourceAnimator.Library;
                if (bodyCollider != null)
                {
                    actor.BodyCollider.size = bodyCollider.size;
                    actor.BodyCollider.offset = bodyCollider.offset;
                }
                foreach (var oldSlash in actor.Slashes.Values)
                    if (oldSlash.Object != null) UnityEngine.Object.Destroy(oldSlash.Object);
                actor.Slashes.Clear();
                for (int slashIndex = 0; slashIndex < AttackObjectNames.Length; slashIndex++)
                {
                    var source = attacks.Find(AttackObjectNames[slashIndex]);
                    if (source != null)
                        actor.Slashes[AttackSlashTypes[slashIndex]] = CloneSlashObject(hero, actor, source, AttackSlashTypes[slashIndex]);
                }
            }
            _heroDownSlash = GetDownSlashCollider(attacks);
            FindPogoClip(attacks.Find("DownSlash"));
            if (_spellHandler != null) _spellHandler.ConfigureHero(hero);
            _sourceConfigured = true;
        }

        private CloneSlash CloneSlashObject(HeroController hero, CloneActor actor, Transform source, CloneSlashType type)
        {
            var go = new GameObject("CosmicClone" + type);
            go.transform.SetParent(actor.Object.transform, false);
            go.transform.localPosition = hero.transform.InverseTransformPoint(source.position);
            go.transform.localRotation = Quaternion.Inverse(hero.transform.rotation) * source.rotation;
            go.transform.localScale = source.localScale;
            go.SetActive(false);

            var result = new CloneSlash { Object = go };
            var sourceSprite = source.GetComponent<tk2dSprite>();
            if (sourceSprite != null && sourceSprite.Collection != null)
            {
                result.Sprite = go.AddComponent<tk2dSprite>();
                result.Sprite.SetSprite(sourceSprite.Collection, sourceSprite.spriteId);
            }
            var sourceAnimator = source.GetComponent<tk2dSpriteAnimator>();
            if (sourceAnimator != null && sourceAnimator.Library != null)
            {
                result.Animator = go.AddComponent<tk2dSpriteAnimator>();
                result.Animator.Library = sourceAnimator.Library;
                if (sourceAnimator.CurrentClip != null) result.Animator.Play(sourceAnimator.CurrentClip.name);
            }
            var sourceMesh = source.GetComponent<MeshFilter>();
            if (sourceMesh != null)
            {
                var mesh = go.GetComponent<MeshFilter>() ?? go.AddComponent<MeshFilter>();
                mesh.sharedMesh = sourceMesh.sharedMesh;
            }
            var sourceRenderer = source.GetComponent<MeshRenderer>();
            if (sourceRenderer != null)
            {
                result.Renderer = go.GetComponent<MeshRenderer>() ?? go.AddComponent<MeshRenderer>();
                result.Renderer.sharedMaterials = sourceRenderer.sharedMaterials;
                result.Renderer.sortingLayerID = sourceRenderer.sortingLayerID;
                result.Renderer.sortingOrder = sourceRenderer.sortingOrder + 1;
                result.Renderer.enabled = false;
            }

            var sourceCollider = source.GetComponent<PolygonCollider2D>();
            if (sourceCollider != null)
            {
                result.Collider = go.AddComponent<PolygonCollider2D>();
                result.Collider.pathCount = sourceCollider.pathCount;
                for (int path = 0; path < sourceCollider.pathCount; path++)
                    result.Collider.SetPath(path, sourceCollider.GetPath(path));
                result.Collider.offset = sourceCollider.offset;
                result.Collider.isTrigger = true;
                result.Collider.enabled = false;
                result.Damage = go.AddComponent<CloneDamageTrigger>();
                result.Damage.Initialize(result.Collider);
                result.Damage.EnableEnemyDamage(AttackTypes.Nail);
            }

            var sourceAudio = source.GetComponent<AudioSource>();
            result.Audio = go.AddComponent<AudioSource>();
            result.Audio.playOnAwake = false;
            result.Audio.loop = false;
            result.Audio.pitch = 0.85f;
            result.Audio.spatialBlend = 0.7f;
            if (sourceAudio != null) result.Audio.clip = sourceAudio.clip;
            return result;
        }

        private static PolygonCollider2D GetDownSlashCollider(Transform attacks)
        {
            var downSlash = attacks == null ? null : attacks.Find("DownSlash");
            return downSlash == null ? null : downSlash.GetComponent<PolygonCollider2D>();
        }

        private static CloneSlashType GetActiveSlash(HeroController hero)
        {
            var attacks = hero.transform.Find("Attacks");
            if (attacks == null) return CloneSlashType.None;
            for (int i = 0; i < AttackObjectNames.Length; i++)
            {
                var child = attacks.Find(AttackObjectNames[i]);
                if (child == null) continue;
                var renderer = child.GetComponent<MeshRenderer>();
                var collider = child.GetComponent<PolygonCollider2D>();
                if (child.gameObject.activeInHierarchy &&
                    ((renderer != null && renderer.enabled) || (collider != null && collider.enabled))) return AttackSlashTypes[i];
            }
            return CloneSlashType.None;
        }

        private CloneSlashType PollSlashStates(HeroController hero, float now, out bool slashStarted)
        {
            slashStarted = false;
            CloneSlashType firstActive = CloneSlashType.None;
            var attacks = hero.transform.Find("Attacks");
            for (int i = 0; i < AttackObjectNames.Length; i++)
            {
                var child = attacks == null ? null : attacks.Find(AttackObjectNames[i]);
                bool active = false;
                if (child != null && child.gameObject.activeInHierarchy)
                {
                    var renderer = child.GetComponent<MeshRenderer>();
                    var collider = child.GetComponent<PolygonCollider2D>();
                    active = (renderer != null && renderer.enabled) || (collider != null && collider.enabled);
                }
                if (active && !_wasSlashingByDirection[i])
                {
                    RecordSlashEvent(AttackSlashTypes[i], GetCurrentSlashClip(hero, AttackSlashTypes[i]), now);
                    slashStarted = true;
                }
                _wasSlashingByDirection[i] = active;
                if (active && firstActive == CloneSlashType.None) firstActive = AttackSlashTypes[i];
            }
            return firstActive;
        }

        private void OnNailSlashStart(On.NailSlash.orig_StartSlash orig, NailSlash self)
        {
            orig(self);
            if (self == null) return;
            CloneSlashType type = GetSlashTypeFromName(self.transform.name);
            if (type == CloneSlashType.None && self.transform.parent != null)
                type = GetSlashTypeFromName(self.transform.parent.name);
            if (type == CloneSlashType.None) return;
            var animator = self.GetComponent<tk2dSpriteAnimator>();
            string clipName = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
            RecordSlashEvent(type, clipName, Time.time);
        }

        private void RecordSlashEvent(CloneSlashType type, string clipName, float timestamp)
        {
            if (type == CloneSlashType.None) return;
            if (_slashEvents.Count > 0)
            {
                var previous = _slashEvents[_slashEvents.Count - 1];
                if (previous.Type == type && Mathf.Abs(previous.Timestamp - timestamp) < 0.06f) return;
            }
            _slashEvents.Add(new SlashEvent { Timestamp = timestamp, Type = type, ClipName = clipName });
        }

        private static CloneSlashType GetSlashTypeFromName(string name)
        {
            if (string.Equals(name, "Slash", StringComparison.OrdinalIgnoreCase)) return CloneSlashType.Slash;
            if (string.Equals(name, "AltSlash", StringComparison.OrdinalIgnoreCase)) return CloneSlashType.AltSlash;
            if (string.Equals(name, "UpSlash", StringComparison.OrdinalIgnoreCase)) return CloneSlashType.UpSlash;
            if (string.Equals(name, "DownSlash", StringComparison.OrdinalIgnoreCase)) return CloneSlashType.DownSlash;
            if (string.Equals(name, "WallSlash", StringComparison.OrdinalIgnoreCase)) return CloneSlashType.WallSlash;
            return CloneSlashType.None;
        }

        private static string GetCurrentSlashClip(HeroController hero, CloneSlashType type)
        {
            if (type == CloneSlashType.None) return null;
            int index = (int)type - 1;
            var attacks = hero.transform.Find("Attacks");
            var slash = attacks == null || index < 0 || index >= AttackObjectNames.Length ? null : attacks.Find(AttackObjectNames[index]);
            var animator = slash == null ? null : slash.GetComponent<tk2dSpriteAnimator>();
            var clip = animator == null ? null : animator.CurrentClip;
            return clip == null ? null : clip.name;
        }

        private void AdvanceClones(float now, GlobalSettings settings)
        {
            int count = Mathf.Clamp(settings.CloneCount, 1, MaximumClones);
            float firstDelay = Mathf.Clamp(settings.InitialSpawnDelay, 0.5f, 5f);
            float spacing = Mathf.Clamp(settings.CloneSpacing, 0.5f, 3f);
            for (int i = 0; i < _clones.Count; i++)
            {
                var actor = _clones[i];
                if (i >= count) { Hide(actor); continue; }
                float delay = firstDelay + i * spacing;
                if (float.IsNaN(_firstRecordedTimestamp) || now - _firstRecordedTimestamp < delay) { Hide(actor); continue; }
                PlayerSnapshot snapshot;
                if (!TryFindSnapshot(now - delay, out snapshot)) { Hide(actor); continue; }
                ApplySnapshot(actor, snapshot, i, settings);
            }
        }

        private bool TryFindSnapshot(float targetTime, out PlayerSnapshot result)
        {
            result = default(PlayerSnapshot);
            if (_history.Count == 0 || targetTime < _history[0].Timestamp || targetTime > _history[_history.Count - 1].Timestamp) return false;
            int best = 0;
            float distance = Mathf.Abs(_history[0].Timestamp - targetTime);
            for (int i = 1; i < _history.Count; i++)
            {
                float candidate = Mathf.Abs(_history[i].Timestamp - targetTime);
                if (candidate < distance) { best = i; distance = candidate; }
                if (_history[i].Timestamp > targetTime && candidate > distance) break;
            }
            result = _history[best];
            return true;
        }

        private void ApplySnapshot(CloneActor actor, PlayerSnapshot snapshot, int index, GlobalSettings settings)
        {
            bool hadSnapshot = actor.HasSnapshot;
            bool landed = hadSnapshot && !actor.LastSnapshot.IsGrounded && snapshot.IsGrounded;
            bool wasDashing = hadSnapshot && IsDashAnimation(actor.LastSnapshot.AnimationClipName);
            bool dashStarted = IsDashAnimation(snapshot.AnimationClipName) && !wasDashing;
            actor.Object.transform.position = snapshot.Position;
            actor.Object.transform.localScale = snapshot.LocalScale;
            if (!string.IsNullOrEmpty(snapshot.AnimationClipName))
            {
                var current = actor.Animator.CurrentClip;
                if (current == null || current.name != snapshot.AnimationClipName) actor.Animator.Play(snapshot.AnimationClipName);
                actor.Animator.SetFrame(snapshot.AnimationFrame);
            }
            Color tint = GetTint(settings.Color, index);
            actor.Sprite.color = tint;
            SetParticleTint(actor.ShadowParticles, tint);
            actor.Damage.SetDamage(settings.CloneDamage);
            bool wasHidden = !actor.Object.activeSelf;
            actor.Object.SetActive(true);
            if (wasHidden)
            {
                if (_spawnClip != null) AudioSource.PlayClipAtPoint(_spawnClip, snapshot.Position, 0.7f);
                if (actor.ShadowParticles != null) { actor.ShadowParticles.Play(); actor.ShadowParticles.Emit(15); }
            }
            if (_humClip != null)
            {
                if (actor.Hum.clip != _humClip) actor.Hum.clip = _humClip;
                if (!actor.Hum.isPlaying) actor.Hum.Play();
            }

            actor.LastSlashType = snapshot.SlashType;
            float targetTime = Time.time - Mathf.Clamp(settings.InitialSpawnDelay, 0.5f, 5f) -
                index * Mathf.Clamp(settings.CloneSpacing, 0.5f, 3f);
            ReplaySlashEvents(actor, targetTime, tint, settings.CloneDamage);
            UpdateSlashes(actor);
            if (snapshot.SpellJustStarted && actor.LastSpellTimestamp != snapshot.Timestamp)
            {
                actor.LastSpellTimestamp = snapshot.Timestamp;
                if (_spellHandler != null) _spellHandler.Replay(actor.Object, actor.Sprite, snapshot, settings.CloneDamage, tint, snapshot.LocalScale.x);
            }

            if (dashStarted && actor.ShadowParticles != null) actor.ShadowParticles.Emit(15);
            if (landed)
            {
                if (_landingClip != null) actor.Footsteps.PlayOneShot(_landingClip, 0.65f);
                if (actor.ShadowParticles != null) actor.ShadowParticles.Emit(15);
            }
            PlayFootstep(actor, snapshot);
            if (actor.ShadowParticles != null)
            {
                var emission = actor.ShadowParticles.emission;
                bool moving = hadSnapshot && (snapshot.Position - actor.LastSnapshot.Position).sqrMagnitude > 0.0004f;
                emission.rateOverTime = moving ? 18f : 0f;
            }
            actor.LastSnapshot = snapshot;
            actor.HasSnapshot = true;
        }

        private void ReplaySlashEvents(CloneActor actor, float targetTime, Color tint, int damage)
        {
            for (int i = 0; i < _slashEvents.Count; i++)
            {
                var slashEvent = _slashEvents[i];
                if (slashEvent.Timestamp <= actor.LastSlashEventTimestamp || slashEvent.Timestamp > targetTime) continue;
                actor.LastSlashEventTimestamp = slashEvent.Timestamp;
                StartSlash(actor, slashEvent.Type, slashEvent.ClipName, tint, damage);
            }
        }

        private static void StartSlash(CloneActor actor, CloneSlashType type, string clipName, Color tint, int damage)
        {
            CloneSlash slash;
            if (!actor.Slashes.TryGetValue(type, out slash)) return;
            foreach (var activeSlash in actor.Slashes.Values) HideSlash(activeSlash);
            slash.Object.SetActive(true);
            slash.Collider.enabled = true;
            slash.Damage.SetDamage(damage);
            slash.Damage.BeginSwing();
            if (slash.Renderer != null)
            {
                slash.Renderer.enabled = true;
                var material = slash.Renderer.material;
                if (material != null && material.HasProperty("_Color")) material.color = tint;
            }
            if (slash.Sprite != null) slash.Sprite.color = tint;
            if (slash.Animator != null)
            {
                slash.Animator.Stop();
                if (!string.IsNullOrEmpty(clipName)) slash.Animator.Play(clipName);
                slash.Animator.PlayFromFrame(0);
            }
            slash.ActiveUntil = Time.time + 0.15f;
            if (slash.Audio != null && slash.Audio.clip != null)
            {
                slash.Audio.pitch = 0.85f;
                slash.Audio.PlayOneShot(slash.Audio.clip);
            }
        }

        private static void UpdateSlashes(CloneActor actor)
        {
            foreach (var slash in actor.Slashes.Values)
                if (slash.Object.activeSelf && Time.time >= slash.ActiveUntil) HideSlash(slash);
        }

        private static void HideSlash(CloneSlash slash)
        {
            slash.Collider.enabled = false;
            if (slash.Renderer != null) slash.Renderer.enabled = false;
            if (slash.Audio != null && slash.Audio.isPlaying) slash.Audio.Stop();
            slash.Object.SetActive(false);
        }

        private void CheckPlayerPogo(HeroController hero)
        {
            if (_heroDownSlash == null || !_heroDownSlash.enabled || !_heroDownSlash.gameObject.activeInHierarchy)
            {
                _pogoTriggeredThisSwing = false;
                return;
            }
            if (_pogoTriggeredThisSwing) return;
            Physics2D.SyncTransforms();
            for (int i = 0; i < _clones.Count; i++)
            {
                var actor = _clones[i];
                if (!actor.Object.activeInHierarchy) continue;
                if (CollidersOverlap(_heroDownSlash, actor.BodyCollider)) { Pogo(hero, actor.Object.transform.position); return; }
                foreach (var slash in actor.Slashes.Values)
                {
                    if (slash.Object.activeInHierarchy && slash.Collider.enabled && CollidersOverlap(_heroDownSlash, slash.Collider))
                    {
                        Pogo(hero, slash.Object.transform.position);
                        return;
                    }
                }
            }
        }

        private static bool CollidersOverlap(Collider2D first, Collider2D second)
        {
            if (first == null || second == null || !first.enabled || !second.enabled ||
                !first.gameObject.activeInHierarchy || !second.gameObject.activeInHierarchy) return false;
            if (first.IsTouching(second)) return true;
            if (first.Distance(second).isOverlapped) return true;
            return first.bounds.Intersects(second.bounds);
        }

        private void Pogo(HeroController hero, Vector3 hitPosition)
        {
            _pogoTriggeredThisSwing = true;
            hero.ResetAirMoves();
            hero.Bounce();
            if (_pogoClip != null) AudioSource.PlayClipAtPoint(_pogoClip, hitPosition, 0.8f);
        }

        private void FindPogoClip(Transform downSlash)
        {
            var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
            _pogoClip = FindNamedClip(clips, "sword_hit") ?? FindNamedClip(clips, "enemy_damage");
            if (_pogoClip == null && downSlash != null)
            {
                var source = downSlash.GetComponent<AudioSource>();
                if (source != null) _pogoClip = source.clip;
            }
            CloneEnemyCombat.ImpactClip = _pogoClip;
        }

        private void FindCloneAudio(HeroController hero)
        {
            if (_spawnClip != null && _humClip != null) return;
            var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
            if (_spawnClip == null) _spawnClip = FindNamedClip(clips, "shade") ?? FindNamedClip(clips, "shadow") ?? FindNamedClip(clips, "void");
            if (_humClip == null) _humClip = FindNamedClip(clips, "hum") ?? FindNamedClip(clips, "shadow") ?? _spawnClip;
            if (hero == null || (_spawnClip != null && _humClip != null)) return;
            var sources = hero.GetComponents<AudioSource>();
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] == null || sources[i].clip == null) continue;
                if (_spawnClip == null) _spawnClip = sources[i].clip;
                if (_humClip == null && sources[i].clip != _spawnClip) _humClip = sources[i].clip;
            }
            if (_humClip == null) _humClip = _spawnClip;
        }

        private void ExtractHeroFootsteps(HeroController hero)
        {
            if (hero == null || (_runFootstepClip != null && _walkFootstepClip != null && _landingClip != null)) return;
            var components = hero.GetComponents<Component>();
            Component audioController = null;
            for (int i = 0; i < components.Length; i++)
            {
                if (components[i] != null && components[i].GetType().Name == "HeroAudioController")
                {
                    audioController = components[i];
                    break;
                }
            }
            if (audioController == null) return;

            if (_runFootstepClip == null)
                _runFootstepClip = ReadAudioClip(audioController, "footStepsRun") ?? ReadAudioClip(audioController, "footStepsRunAudioSource");
            if (_walkFootstepClip == null)
                _walkFootstepClip = ReadAudioClip(audioController, "footStepsWalk") ?? ReadAudioClip(audioController, "footStepsWalkAudioSource");
            if (_landingClip == null)
                _landingClip = ReadAudioClip(audioController, "landing") ??
                    ReadAudioClip(audioController, "landingAudioSource") ??
                    ReadAudioClip(audioController, "softLandClip") ??
                    ReadAudioClip(audioController, "hardLandClip") ??
                    ReadAudioClip(audioController, "landAudioSource");
        }

        private static AudioClip ReadAudioClip(object target, string memberName)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object value = null;
            var type = target.GetType();
            var field = type.GetField(memberName, flags);
            if (field != null) value = field.GetValue(target);
            if (value == null)
            {
                var property = type.GetProperty(memberName, flags);
                if (property != null)
                {
                    try { value = property.GetValue(target, null); }
                    catch { value = null; }
                }
            }
            if (value is AudioClip) return (AudioClip)value;
            var source = value as AudioSource;
            if (source != null) return source.clip;
            var component = value as Component;
            if (component != null)
            {
                source = component.GetComponent<AudioSource>() ?? component.GetComponentInChildren<AudioSource>(true);
                if (source != null) return source.clip;
            }
            var gameObject = value as GameObject;
            if (gameObject != null)
            {
                source = gameObject.GetComponent<AudioSource>() ?? gameObject.GetComponentInChildren<AudioSource>(true);
                if (source != null) return source.clip;
            }
            if (value != null)
            {
                var clipField = value.GetType().GetField("clip", flags);
                if (clipField != null) return clipField.GetValue(value) as AudioClip;
                var clipProperty = value.GetType().GetProperty("clip", flags);
                if (clipProperty != null)
                {
                    try { return clipProperty.GetValue(value, null) as AudioClip; }
                    catch { return null; }
                }
            }
            return null;
        }

        private void TrimHistory(float now, GlobalSettings settings)
        {
            int count = Mathf.Clamp(settings.CloneCount, 1, MaximumClones);
            float retention = Mathf.Clamp(settings.InitialSpawnDelay, 0.5f, 5f) +
                count * Mathf.Clamp(settings.CloneSpacing, 0.5f, 3f) + 1f;
            float cutoff = now - retention;
            int removeCount = 0;
            while (removeCount < _history.Count - 1 && _history[removeCount].Timestamp < cutoff) removeCount++;
            if (removeCount > 0) _history.RemoveRange(0, removeCount);
            removeCount = 0;
            while (removeCount < _slashEvents.Count && _slashEvents[removeCount].Timestamp < cutoff) removeCount++;
            if (removeCount > 0) _slashEvents.RemoveRange(0, removeCount);
        }

        private static AudioClip FindNamedClip(AudioClip[] clips, string namePart)
        {
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null && clips[i].name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) return clips[i];
            return null;
        }

        private void ResetForRoomTransition()
        {
            ClearHistory();
            HideAll();
            _pauseHidden = false;
            _previousPauseState = false;
            _sourceConfigured = false;
            _heroDownSlash = null;
            _pendingSceneWarning = true;
            _pogoTriggeredThisSwing = false;
            if (isInitialSaveLoad && _waitingForInitialBenchLeave)
            {
                sawPlayerAtBench = false;
                _benchWaitScenePending = true;
            }
            if (_spellHandler != null) _spellHandler.ResetForRoomTransition();
        }

        private void ClearHistory()
        {
            _history.Clear();
            _slashEvents.Clear();
            _firstRecordedTimestamp = float.NaN;
            for (int i = 0; i < _wasSlashingByDirection.Length; i++) _wasSlashingByDirection[i] = false;
        }

        private void HideAllAndClear()
        {
            ClearHistory();
            HideAll();
        }

        private void HideAll()
        {
            for (int i = 0; i < _clones.Count; i++) Hide(_clones[i]);
        }

        private void Hide(CloneActor actor)
        {
            if (actor.Hum != null && actor.Hum.isPlaying) actor.Hum.Stop();
            if (actor.ShadowParticles != null) actor.ShadowParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            foreach (var slash in actor.Slashes.Values) HideSlash(slash);
            actor.Object.SetActive(false);
            actor.HasSnapshot = false;
            actor.LastSlashType = CloneSlashType.None;
        }

        internal void SettingsChanged()
        {
            if (!CosmicCloneMod.Settings.ModEnabled)
            {
                HideAllAndClear();
                if (_spellHandler != null) _spellHandler.ClearEffects();
            }
        }

        private static Color GetTint(CloneColor color, int index)
        {
            Color tint;
            switch (color)
            {
                case CloneColor.VoidBlack: tint = new Color(0.08f, 0.08f, 0.12f, 0.68f); break;
                case CloneColor.CrimsonRed: tint = new Color(0.85f, 0.12f, 0.20f, 0.68f); break;
                default: tint = new Color(0.48f, 0.18f, 0.82f, 0.68f); break;
            }
            float shade = 1f - Mathf.Min(index * 0.055f, 0.22f);
            tint.r *= shade;
            tint.g *= shade;
            tint.b *= shade;
            tint.a *= 1f - index * 0.045f;
            return tint;
        }
    }
}
