using System;
using System.Collections.Generic;
using FPSGame.Shared.Simulation;
using UnityEngine;

namespace FPSGame.Client
{
    // 播放开火相关的枪口火光、弹道线、命中特效与占位音效，并统一销毁到期或清理的表现对象。
    public sealed class ShotEffects : IDisposable
    {
        // 枪口火光的显示寿命，单位为秒。
        private const float MuzzleFlashSeconds = 0.06f;

        // 弹道线的显示寿命，单位为秒。
        private const float TracerSeconds = 0.12f;

        // 命中点特效的显示寿命，单位为秒。
        private const float HitSeconds = 0.25f;

        // 枪口火光沿射线方向延伸的长度，单位为米。
        private const float MuzzleLength = 0.35f;

        // 枪口火光的线宽，单位为米。
        private const float MuzzleWidth = 0.08f;

        // 弹道线的线宽，单位为米。
        private const float TracerWidth = 0.03f;

        // 命中点小球的起始直径，单位为米。
        private const float HitStartScale = 0.12f;

        // 命中点小球的结束直径，单位为米，播放期间由小放大。
        private const float HitEndScale = 0.3f;

        // 枪声的播放音量。
        private const float ShotVolume = 0.8f;

        // 命中音的播放音量。
        private const float HitVolume = 0.65f;

        // 占位音效的采样率。
        private const int AudioSampleRate = 44100;

        // 占位枪声的时长，单位为秒。
        private const float ShotAudioSeconds = 0.08f;

        // 玩家命中占位音的时长，单位为秒。
        private const float PlayerHitAudioSeconds = 0.06f;

        // 场景命中占位音的时长，单位为秒。
        private const float SceneHitAudioSeconds = 0.08f;

        // 玩家命中占位音的主频率，高于场景命中音以便听感区分。
        private const float PlayerHitFrequency = 880f;

        // 场景命中占位音的主频率。
        private const float SceneHitFrequency = 220f;

        // 敌人受击事件特效的显示寿命，单位为秒。
        private const float EnemyHitEffectSeconds = 0.2f;

        // 敌人死亡事件特效的显示寿命，单位为秒。
        private const float EnemyDeathEffectSeconds = 0.45f;

        // 敌人受击特效小球的起始与结束直径，单位为米。
        private const float EnemyHitStartScale = 0.16f;
        private const float EnemyHitEndScale = 0.38f;

        // 敌人死亡特效小球的起始与结束直径，单位为米。
        private const float EnemyDeathStartScale = 0.25f;
        private const float EnemyDeathEndScale = 0.85f;

        // 敌人死亡占位音的时长与主频率。
        private const float EnemyDeathAudioSeconds = 0.22f;
        private const float EnemyDeathFrequency = 160f;

        // 枪口火光的颜色。
        private static readonly Color MuzzleColor = new Color(1f, 0.85f, 0.35f, 1f);

        // 弹道线的颜色。
        private static readonly Color TracerColor = new Color(0.75f, 0.95f, 1f, 1f);

        // 命中玩家的特效颜色。
        private static readonly Color PlayerHitColor = new Color(1f, 0.25f, 0.2f, 1f);

        // 命中场景的特效颜色，与玩家命中颜色不同。
        private static readonly Color SceneHitColor = new Color(1f, 0.82f, 0.25f, 1f);

        // 敌人受击事件特效颜色。
        private static readonly Color EnemyHitColor = new Color(1f, 0.35f, 0.15f, 1f);

        // 敌人死亡事件特效颜色。
        private static readonly Color EnemyDeathColor = new Color(0.85f, 0.1f, 0.1f, 1f);

        // 特效根对象，所有临时特效与音源挂在其下方便统一清理。
        private readonly GameObject root;

        // 单局资源集合提供的线段特效模板。
        private readonly GameObject template;

        // 单局资源集合提供的基础材质模板，用于创建命中特效临时材质。
        private readonly Material capsuleBaseMaterial;

        // 正在播放的特效列表，由 Update 驱动寿命并在到期后销毁。
        private readonly List<ActiveEffect> activeEffects = new List<ActiveEffect>();

        // 播放占位音效的 2D 音源，随根对象一起销毁。
        private readonly AudioSource audioSource;

        // 代码生成的枪声。
        private readonly AudioClip shotClip;

        // 代码生成的玩家命中音。
        private readonly AudioClip playerHitClip;

        // 代码生成的场景命中音。
        private readonly AudioClip sceneHitClip;

        // 代码生成的敌人死亡事件占位音。
        private readonly AudioClip enemyDeathClip;

        // 创建特效根对象、保存注入模板并生成占位音频。
        public ShotEffects(GameObject template, Material capsuleBaseMaterial)
        {
            root = new GameObject("ShotEffects");
            this.template = template;
            this.capsuleBaseMaterial = capsuleBaseMaterial;

            // 使用 2D 音源播放本地开火与命中反馈，不随距离衰减。
            audioSource = root.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;

            shotClip = CreateShotClip();
            playerHitClip = CreateToneClip("HitPlayerAudio", PlayerHitAudioSeconds, PlayerHitFrequency);
            sceneHitClip = CreateToneClip("HitSceneAudio", SceneHitAudioSeconds, SceneHitFrequency);
            enemyDeathClip = CreateToneClip("EnemyDeathAudio", EnemyDeathAudioSeconds, EnemyDeathFrequency);
        }

        // 立即播放枪口火光与枪声，用于本地开火的预测反馈。
        public void PlayMuzzle(Vector3 origin, Vector3 direction)
        {
            // 沿开火方向绘制一段短亮线表示枪口火光，起点取角色武器枪口位置。
            var start = origin;
            var forward = direction;
            if (forward.sqrMagnitude > 0f)
            {
                forward.Normalize();
            }

            AddLine(start, start + forward * MuzzleLength, MuzzleColor, MuzzleWidth, MuzzleFlashSeconds);
            PlayClip(shotClip, ShotVolume);
        }

        // 从开火枪口位置到服务端返回的命中点绘制弹道线。
        public void PlayTracer(Vector3 origin, Vector3 end)
        {
            AddLine(origin, end, TracerColor, TracerWidth, TracerSeconds);
        }

        // 在命中点播放命中特效与命中音，玩家命中与场景命中使用不同颜色和音高。
        public void PlayHit(Vec3 point, bool hitPlayer)
        {
            // 命中点使用短生命周期小球表现，随后按寿命销毁。
            SpawnSphereEffect(point, hitPlayer ? "HitPlayerEffect" : "HitSceneEffect",
                hitPlayer ? PlayerHitColor : SceneHitColor, HitSeconds, HitStartScale, HitEndScale);

            PlayClip(hitPlayer ? playerHitClip : sceneHitClip, HitVolume);
        }

        // 在敌人位置播放受击事件特效，不改动敌人状态。
        public void PlayEnemyHit(Vec3 point)
        {
            SpawnSphereEffect(point, "EnemyHitEventEffect", EnemyHitColor,
                EnemyHitEffectSeconds, EnemyHitStartScale, EnemyHitEndScale);
        }

        // 在敌人位置播放死亡事件特效与占位音效。
        public void PlayEnemyDeath(Vec3 point)
        {
            SpawnSphereEffect(point, "EnemyDeathEventEffect", EnemyDeathColor,
                EnemyDeathEffectSeconds, EnemyDeathStartScale, EnemyDeathEndScale);
            PlayClip(enemyDeathClip, HitVolume);
        }

        // 在指定位置创建随寿命放大的小球特效并登记到活动特效列表。
        private void SpawnSphereEffect(Vec3 point, string name, Color color, float lifetime, float startScale, float endScale)
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.transform.SetParent(root.transform, false);
            sphere.transform.position = ToVector3(point);
            sphere.transform.localScale = Vector3.one * startScale;

            // 移除自带碰撞体，命中特效只用于视觉显示。
            var primitiveCollider = sphere.GetComponent<Collider>();
            if (primitiveCollider != null)
            {
                UnityEngine.Object.Destroy(primitiveCollider);
            }

            // 使用 URP Lit 模板材质着色，避免默认材质在 URP 下显示异常。
            var material = CreateMaterial(color);
            var renderer = sphere.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }

            activeEffects.Add(new ActiveEffect
            {
                GameObject = sphere,
                Transform = sphere.transform,
                Material = material,
                Lifetime = lifetime,
                StartScale = startScale,
                EndScale = endScale
            });
        }

        // 推进所有特效的寿命并更新缩放，到期后销毁对象与运行时材质。
        public void Update(float deltaTime)
        {
            for (var index = activeEffects.Count - 1; index >= 0; index--)
            {
                var effect = activeEffects[index];
                effect.Elapsed += deltaTime;
                if (effect.Elapsed >= effect.Lifetime)
                {
                    DestroyEffect(effect);
                    activeEffects.RemoveAt(index);
                    continue;
                }

                // 命中点小球随时间均匀放大；线状特效不需要缩放动画。
                if (effect.EndScale > 0f && effect.Transform != null)
                {
                    var alpha = effect.Elapsed / effect.Lifetime;
                    effect.Transform.localScale = Vector3.one * Mathf.Lerp(effect.StartScale, effect.EndScale, alpha);
                }
            }
        }

        // 立即销毁全部活动特效、运行时材质、音源与生成的音频片段，断线或停止运行时调用。
        public void Dispose()
        {
            for (var index = 0; index < activeEffects.Count; index++)
            {
                DestroyEffect(activeEffects[index]);
            }
            activeEffects.Clear();

            // 先停止播放再销毁音源与音频资源，避免销毁后仍有播放引用。
            if (audioSource != null)
            {
                audioSource.Stop();
            }

            DestroyClip(shotClip);
            DestroyClip(playerHitClip);
            DestroyClip(sceneHitClip);
            DestroyClip(enemyDeathClip);
            if (root != null)
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        // 实例化线段模板并设置起止点、颜色、线宽与寿命。
        private void AddLine(Vector3 start, Vector3 end, Color color, float width, float lifetime)
        {
            if (template == null)
            {
                return;
            }

            var instance = UnityEngine.Object.Instantiate(template, root.transform);
            instance.name = "ShotLine";
            var line = instance.GetComponent<LineRenderer>();
            if (line == null)
            {
                UnityEngine.Object.Destroy(instance);
                return;
            }

            // 使用世界坐标设置线段两端，模板位置与缩放不影响表现。
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
            line.startWidth = width;
            line.endWidth = width;
            line.startColor = color;
            line.endColor = color;

            activeEffects.Add(new ActiveEffect
            {
                GameObject = instance,
                Transform = instance.transform,
                Lifetime = lifetime
            });
        }

        // 播放一次性占位音效，片段缺失时保持静默。
        private void PlayClip(AudioClip clip, float volume)
        {
            if (audioSource == null || clip == null)
            {
                return;
            }

            audioSource.PlayOneShot(clip, volume);
        }

        // 使用注入的基础材质创建独立运行时材质并设置命中特效颜色。
        private Material CreateMaterial(Color color)
        {
            var material = new Material(capsuleBaseMaterial);
            material.color = color;
            return material;
        }

        // 销毁单个特效的对象与其独占的运行时材质。
        private static void DestroyEffect(ActiveEffect effect)
        {
            if (effect.Material != null)
            {
                UnityEngine.Object.Destroy(effect.Material);
            }

            if (effect.GameObject != null)
            {
                UnityEngine.Object.Destroy(effect.GameObject);
            }
        }

        // 销毁生成的音频片段，空引用时直接忽略。
        private static void DestroyClip(AudioClip clip)
        {
            if (clip != null)
            {
                UnityEngine.Object.Destroy(clip);
            }
        }

        // 生成短噪声衰减的占位枪声。
        private static AudioClip CreateShotClip()
        {
            var random = new System.Random(1001);
            return CreateClip("ShotAudio", ShotAudioSeconds, index =>
            {
                var time = index / (float)AudioSampleRate;
                var remaining = 1f - time / ShotAudioSeconds;
                var envelope = remaining > 0f ? remaining * remaining : 0f;
                return (float)(random.NextDouble() * 2.0 - 1.0) * envelope * 0.6f;
            });
        }

        // 生成指定时长与频率的正弦衰减占位音效。
        private static AudioClip CreateToneClip(string name, float durationSeconds, float frequency)
        {
            return CreateClip(name, durationSeconds, index =>
            {
                var time = index / (float)AudioSampleRate;
                var remaining = 1f - time / durationSeconds;
                var envelope = remaining > 0f ? remaining : 0f;
                return Mathf.Sin(2f * Mathf.PI * frequency * time) * envelope * 0.5f;
            });
        }

        // 按采样率与采样函数生成单声道音频片段。
        private static AudioClip CreateClip(string name, float durationSeconds, Func<int, float> sampleAt)
        {
            var sampleCount = Mathf.Max(1, Mathf.CeilToInt(durationSeconds * AudioSampleRate));
            var samples = new float[sampleCount];
            for (var index = 0; index < sampleCount; index++)
            {
                samples[index] = sampleAt(index);
            }

            var clip = AudioClip.Create(name, sampleCount, 1, AudioSampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        // 把共享向量转换为 Unity 向量用于显示。
        private static Vector3 ToVector3(Vec3 value)
        {
            return new Vector3(value.X, value.Y, value.Z);
        }

        // 保存单个活动特效的对象、材质、寿命与缩放动画参数。
        private sealed class ActiveEffect
        {
            // 特效物体，到期或清理时销毁。
            public GameObject GameObject;

            // 缓存的 Transform，用于命中特效缩放。
            public Transform Transform;

            // 运行时创建的材质，单独释放；线段特效使用共享材质时为 null。
            public Material Material;

            // 已经播放的时间，单位为秒。
            public float Elapsed;

            // 总寿命，单位为秒。
            public float Lifetime;

            // 命中特效的起始缩放。
            public float StartScale;

            // 命中特效的结束缩放，为 0 表示不做缩放动画。
            public float EndScale;
        }
    }
}
