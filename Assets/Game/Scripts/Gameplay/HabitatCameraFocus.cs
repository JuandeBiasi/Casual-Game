using UnityEngine;

// Move the camera before the popup/tutorial project their world targets in LateUpdate.
[DefaultExecutionOrder(-50)]
public sealed class HabitatCameraFocus : MonoBehaviour
{
    [Header("Câmera do cenário — ângulo preservado")]
    [SerializeField] private Camera worldCamera;
    [SerializeField, Range(1f, 2f)] private float zoomFactor = 1.35f;
    [SerializeField, Min(0.05f)] private float zoomInDuration = 0.4f;
    [SerializeField, Min(0.05f)] private float zoomOutDuration = 0.4f;
    [Tooltip("Posição do habitat na tela, espelhada nos habitats à direita para deixar espaço para a janela.")]
    [SerializeField] private Vector2 focusViewport = new Vector2(0.35f, 0.42f);

    private Collider target;
    private Vector3 originalPosition, startPosition;
    private float originalZoom, startZoom, elapsed;
    private bool originalOrthographic, sessionActive, returning, animating, mirrorHorizontal;

    private void Awake()
    {
        if (worldCamera != null) return;
        Debug.LogWarning("Configure a câmera do foco de habitat.", this);
        enabled = false;
    }

    public void Focus(Collider collider)
    {
        if (!isActiveAndEnabled || worldCamera == null || collider == null || !collider.enabled ||
            !collider.gameObject.activeInHierarchy || worldCamera.WorldToViewportPoint(collider.bounds.center).z <= 0f) return;
        if (sessionActive && !returning && target == collider) return;
        if (!sessionActive)
        {
            // Capture once per complete focus cycle, not on switches or interrupted returns.
            originalPosition = worldCamera.transform.position;
            originalOrthographic = worldCamera.orthographic;
            originalZoom = CurrentZoom();
            sessionActive = true;
        }
        target = collider;
        mirrorHorizontal = Vector3.Dot(collider.bounds.center - originalPosition, worldCamera.transform.right) > 0f;
        returning = false;
        BeginTransition();
    }

    public void Release()
    {
        if (!sessionActive || returning || worldCamera == null) return;
        target = null;
        returning = true;
        BeginTransition();
    }

    private void BeginTransition()
    {
        startPosition = worldCamera.transform.position;
        startZoom = CurrentZoom();
        elapsed = 0f;
        animating = true;
    }

    private float CurrentZoom() => worldCamera.orthographic ? worldCamera.orthographicSize : worldCamera.fieldOfView;

    private void LateUpdate()
    {
        if (!sessionActive || worldCamera == null) return;
        if (worldCamera.orthographic != originalOrthographic) { RestoreImmediately(); return; }
        if (!returning && (target == null || !target.enabled || !target.gameObject.activeInHierarchy)) Release();

        float factor = Mathf.Clamp(zoomFactor, 1f, 2f);
        float destinationZoom = returning ? originalZoom : originalOrthographic
            ? Mathf.Max(0.01f, originalZoom / factor) : ZoomedFieldOfView(originalZoom, factor);
        Vector3 destination = originalPosition;
        if (!returning)
        {
            Vector3 point = target.bounds.center;
            float depth = Vector3.Dot(point - originalPosition, worldCamera.transform.forward);
            float halfHeight = originalOrthographic ? destinationZoom
                : Mathf.Max(worldCamera.nearClipPlane, depth) * Mathf.Tan(destinationZoom * 0.5f * Mathf.Deg2Rad);
            Vector2 viewport = focusViewport;
            if (mirrorHorizontal) viewport.x = 1f - viewport.x;
            destination = FramedPosition(originalPosition, worldCamera.transform.right, worldCamera.transform.up,
                point, halfHeight, Mathf.Max(0.01f, worldCamera.aspect), viewport);
        }

        // Reframe smoothly if screen orientation/aspect or the target changes while focused.
        if (!animating)
        {
            if ((destination - worldCamera.transform.position).sqrMagnitude <= 0.000001f &&
                Mathf.Approximately(CurrentZoom(), destinationZoom)) return;
            BeginTransition();
        }
        elapsed += Time.unscaledDeltaTime;
        float duration = Mathf.Max(0.05f, returning ? zoomOutDuration : zoomInDuration);
        float progress = Mathf.Clamp01(elapsed / duration);
        float ease = Mathf.SmoothStep(0f, 1f, progress);
        Apply(Vector3.Lerp(startPosition, destination, ease), Mathf.Lerp(startZoom, destinationZoom, ease));
        if (progress < 1f) return;

        Apply(destination, destinationZoom); // Exact endpoints prevent drift over repeated opens.
        animating = false;
        if (returning) ResetState();
    }

    internal static float ZoomedFieldOfView(float fieldOfView, float factor) => Mathf.Clamp(
        2f * Mathf.Atan(Mathf.Tan(fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Clamp(factor, 1f, 2f)) * Mathf.Rad2Deg,
        1f, 179f);

    internal static Vector3 FramedPosition(Vector3 origin, Vector3 right, Vector3 up, Vector3 point,
        float halfHeight, float aspect, Vector2 viewport)
    {
        Vector3 offset = point - origin;
        float desiredX = (Mathf.Clamp(viewport.x, 0.1f, 0.9f) - 0.5f) * 2f * halfHeight * aspect;
        float desiredY = (Mathf.Clamp(viewport.y, 0.1f, 0.9f) - 0.5f) * 2f * halfHeight;
        // Pan only parallel to the image plane: no rotation, depth shift or clipping changes.
        return origin + right * (Vector3.Dot(offset, right) - desiredX) + up * (Vector3.Dot(offset, up) - desiredY);
    }

    private void Apply(Vector3 position, float zoom)
    {
        worldCamera.transform.position = position;
        if (originalOrthographic) worldCamera.orthographicSize = zoom;
        else worldCamera.fieldOfView = zoom;
    }

    private void ResetState()
    {
        sessionActive = returning = animating = mirrorHorizontal = false;
        target = null;
    }

    private void RestoreImmediately()
    {
        // A disabled/unloaded controller cannot finish an animation; never leave the camera zoomed.
        if (sessionActive && worldCamera != null) Apply(originalPosition, originalZoom);
        ResetState();
    }

    private void OnDisable() => RestoreImmediately();
    private void OnDestroy() => RestoreImmediately();
}
