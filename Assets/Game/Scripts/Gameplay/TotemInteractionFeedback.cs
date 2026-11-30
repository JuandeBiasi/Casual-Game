using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(PrimordialTree))]
public sealed class TotemInteractionFeedback : MonoBehaviour
{
    [Header("Parte visual (sem alterar o collider)")]
    [SerializeField] private Transform visualRoot;

    [Header("Aura de natureza")]
    [FormerlySerializedAs("outlineMaterial")]
    [SerializeField] private Material auraMaterial;
    [SerializeField, ColorUsage(true, true)] private Color auraColor = new Color(0.53f, 0.92f, 0.49f, 0.85f);
    [SerializeField, Range(0f, 24f)] private float auraParticlesPerSecond = 11f;
    [SerializeField, Range(0.85f, 1.6f)] private float auraSpread = 0.98f;

    [Header("Pop ao toque")]
    [SerializeField, Range(0f, 0.2f)] private float scaleAmount = 0.06f;
    [SerializeField, Min(0.05f)] private float scaleDuration = 0.2f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private readonly System.Random visualRandom = new System.Random();
    private PrimordialTree totem;
    private ParticleSystem aura;
    private Material runtimeAuraMaterial;
    private Texture2D auraTexture;
    private Vector3 auraExtents;
    private float emissionBudget;
    private Vector3 originalScale;
    private float currentScale = 1f;
    private float pulseStartScale = 1f;
    private float elapsed;
    private bool canScale;
    private bool pulsing;

    private void Awake()
    {
        totem = GetComponent<PrimordialTree>();
        canScale = visualRoot != null && visualRoot != transform;
        if (canScale) originalScale = visualRoot.localScale;
        if (auraMaterial != null) CreateAura();
        else Debug.LogWarning("Configure o material da aura do totem.", this);
    }

    private void OnEnable()
    {
        if (totem != null) totem.ManaTapped += HandleManaTapped;
        emissionBudget = 0f;
        if (aura != null) aura.Play(false);
    }

    private void OnDisable()
    {
        if (totem != null) totem.ManaTapped -= HandleManaTapped;
        pulsing = false;
        currentScale = 1f;
        if (canScale && visualRoot != null) visualRoot.localScale = originalScale;
        if (aura != null) aura.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void HandleManaTapped(int gainedMana)
    {
        if (!canScale || visualRoot == null || gainedMana <= 0) return;
        pulseStartScale = currentScale;
        elapsed = 0f;
        pulsing = true;
    }

    private void Update()
    {
        if (aura != null) EmitAura(Time.unscaledDeltaTime);
        if (!pulsing || visualRoot == null) return;
        elapsed += Time.unscaledDeltaTime;
        float progress = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, scaleDuration));
        float peak = 1f + Mathf.Clamp(scaleAmount, 0f, 0.2f);

        if (progress < 0.3f)
        {
            float attack = progress / 0.3f;
            currentScale = Mathf.Lerp(pulseStartScale, peak, 1f - (1f - attack) * (1f - attack));
        }
        else
        {
            currentScale = Mathf.Lerp(peak, 1f, Mathf.SmoothStep(0f, 1f, (progress - 0.3f) / 0.7f));
        }

        visualRoot.localScale = originalScale * currentScale;
        if (progress >= 1f)
        {
            pulsing = false;
            currentScale = 1f;
            visualRoot.localScale = originalScale;
        }
    }

    private void CreateAura()
    {
        Bounds bounds = GetAuraBounds();
        auraExtents = Vector3.Max(bounds.extents, new Vector3(0.18f, 0.25f, 0.18f));

        // Independent of the model and its tap scale: the effect adds no collider or lights.
        var effect = new GameObject("TotemGreenAura (runtime)") { layer = gameObject.layer, hideFlags = HideFlags.DontSave };
        effect.SetActive(false);
        effect.transform.SetParent(transform, false);
        effect.transform.localPosition = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        aura = effect.AddComponent<ParticleSystem>();
        var main = aura.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.useUnscaledTime = true;
        main.maxParticles = 64;

        var emission = aura.emission; emission.enabled = false;
        var shape = aura.shape; shape.enabled = false;

        // Gentle local eddies keep the wisps from reading like a jet of sparks.
        float width = Mathf.Min(auraExtents.x, auraExtents.z);
        var breeze = aura.noise;
        breeze.enabled = true;
        breeze.quality = ParticleSystemNoiseQuality.Low;
        breeze.strength = width * 0.08f;
        breeze.frequency = 0.45f;
        breeze.scrollSpeed = 0.16f;

        var size = aura.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.82f), new Keyframe(0.48f, 1f), new Keyframe(1f, 0.88f)));

        var fade = aura.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.42f, 0.17f),
                new GradientAlphaKey(1f, 0.44f), new GradientAlphaKey(0.58f, 0.72f),
                new GradientAlphaKey(0.16f, 0.91f), new GradientAlphaKey(0f, 1f) });
        fade.color = new ParticleSystem.MinMaxGradient(gradient);

        auraTexture = HabitatStateAura.CreateSparkTexture();
        runtimeAuraMaterial = new Material(auraMaterial) { name = "Totem Green Aura (runtime)", hideFlags = HideFlags.DontSave };
        runtimeAuraMaterial.SetTexture(BaseMapId, auraTexture);
        runtimeAuraMaterial.SetColor(BaseColorId, auraColor);
        var renderer = aura.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = runtimeAuraMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortMode = ParticleSystemSortMode.Distance;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV });
        HabitatStateAura.ConfigureRenderer(renderer);
        effect.SetActive(true);
    }

    private Bounds GetAuraBounds()
    {
        if (visualRoot != null && TryVisualBounds(visualRoot, out Bounds bounds)) return bounds;
        if (visualRoot != transform && TryVisualBounds(transform, out bounds)) return bounds;
        var hitbox = GetComponent<BoxCollider>();
        return hitbox != null ? new Bounds(hitbox.center, hitbox.size) : new Bounds(Vector3.zero, Vector3.one);
    }

    private bool TryVisualBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (!renderer.enabled || !(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
            Bounds local = renderer.localBounds;
            if (local.size.sqrMagnitude <= 0f) continue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                    (i & 2) == 0 ? local.min.y : local.max.y, (i & 4) == 0 ? local.min.z : local.max.z);
                Vector3 point = transform.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                if (found) bounds.Encapsulate(point);
                else { bounds = new Bounds(point, Vector3.zero); found = true; }
            }
        }
        return found;
    }

    private void EmitAura(float deltaTime)
    {
        emissionBudget = Mathf.Min(4f, emissionBudget + deltaTime * Mathf.Clamp(auraParticlesPerSecond, 0f, 24f));
        while (emissionBudget >= 1f)
        {
            emissionBudget -= 1f;
            float angle = VisualRange(0f, Mathf.PI * 2f);
            float x = Mathf.Cos(angle), z = Mathf.Sin(angle);
            float spread = Mathf.Clamp(auraSpread, 0.85f, 1.6f) * VisualRange(0.84f, 1.14f);
            float width = Mathf.Min(auraExtents.x, auraExtents.z);
            float height = auraExtents.y * 2f;
            bool pollen = VisualRange(0f, 1f) < 0.32f;
            var particle = new ParticleSystem.EmitParams
            {
                position = new Vector3(x * auraExtents.x * spread, height * VisualRange(0.10f, 0.55f), z * auraExtents.z * spread),
                velocity = new Vector3(-z * width * 0.13f, height * VisualRange(0.055f, 0.11f), x * width * 0.13f),
                startLifetime = VisualRange(2.25f, 3.35f),
                startSize = width * (pollen ? VisualRange(0.12f, 0.23f) : VisualRange(0.65f, 1.05f)),
                startColor = pollen ? new Color(1f, 0.98f, 0.63f, VisualRange(0.50f, 0.72f))
                    : new Color(0.82f, 1f, 0.88f, VisualRange(0.20f, 0.32f))
            };
            aura.Emit(particle, 1);
        }
    }

    private float VisualRange(float min, float max) => Mathf.Lerp(min, max, (float)visualRandom.NextDouble());

    private void OnValidate()
    {
        if (runtimeAuraMaterial != null) runtimeAuraMaterial.SetColor(BaseColorId, auraColor);
    }

    private void OnDestroy()
    {
        if (aura != null) Destroy(aura.gameObject);
        if (runtimeAuraMaterial != null) Destroy(runtimeAuraMaterial);
        if (auraTexture != null) Destroy(auraTexture);
    }
}
