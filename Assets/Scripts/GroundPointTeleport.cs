using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Point at the walkable ground and press a controller trigger to teleport.
/// In the editor or a desktop build, a mouse click teleports to the cursor ray.
/// </summary>
public sealed class GroundPointTeleport : MonoBehaviour
{
    [SerializeField] private Transform originRoot;
    [SerializeField] private Camera headCamera;
    [SerializeField] private Collider walkableGround;
    [SerializeField, Min(1f)] private float maximumDistance = 120f;

    private LineRenderer teleportLine;
    private Transform reticle;
    private Material rayMaterial;
    private bool previousLeftTrigger;
    private bool previousRightTrigger;

    private void Awake()
    {
        if (originRoot == null)
            originRoot = transform;

        if (headCamera == null)
            headCamera = GetComponentInChildren<Camera>(true);

        CreateVisuals();
    }

    private void OnDestroy()
    {
        if (rayMaterial != null)
            Destroy(rayMaterial);
    }

    private void Update()
    {
        if (headCamera == null || walkableGround == null)
        {
            SetVisible(false);
            return;
        }

        Ray ray;
        bool pressed;
        bool hasTrackedController = TryGetControllerRay(out ray, out pressed);

        if (!hasTrackedController)
        {
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null)
            {
                SetVisible(false);
                return;
            }

            ray = headCamera.ScreenPointToRay(mouse.position.ReadValue());
            pressed = mouse.leftButton.wasPressedThisFrame;
#else
            SetVisible(false);
            return;
#endif
        }

        if (!TryFindGroundPoint(ray, out RaycastHit groundHit))
        {
            SetVisible(false);
            return;
        }

        SetVisible(true);
        teleportLine.SetPosition(0, ray.origin);
        teleportLine.SetPosition(1, groundHit.point);
        reticle.position = groundHit.point + groundHit.normal * 0.025f;
        reticle.rotation = Quaternion.FromToRotation(Vector3.up, groundHit.normal);

        if (pressed)
            TeleportTo(groundHit.point);
    }

    private bool TryGetControllerRay(out Ray ray, out bool pressed)
    {
        ray = default;
        pressed = false;

        UnityEngine.XR.InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        UnityEngine.XR.InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        bool rightTracked = TryReadPose(right, out Vector3 rightPosition, out Quaternion rightRotation);
        bool leftTracked = TryReadPose(left, out Vector3 leftPosition, out Quaternion leftRotation);

        ReadTrigger(right, ref previousRightTrigger, out bool rightPressed);
        ReadTrigger(left, ref previousLeftTrigger, out bool leftPressed);

        if (leftTracked && leftPressed)
        {
            ray = new Ray(originRoot.TransformPoint(leftPosition), originRoot.rotation * leftRotation * Vector3.forward);
            pressed = true;
            return true;
        }

        if (rightTracked)
        {
            ray = new Ray(originRoot.TransformPoint(rightPosition), originRoot.rotation * rightRotation * Vector3.forward);
            pressed = rightPressed;
            return true;
        }

        if (leftTracked)
        {
            ray = new Ray(originRoot.TransformPoint(leftPosition), originRoot.rotation * leftRotation * Vector3.forward);
            pressed = leftPressed;
            return true;
        }

        return false;
    }

    private static bool TryReadPose(UnityEngine.XR.InputDevice device, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;

        if (!device.isValid ||
            !device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool isTracked) ||
            !isTracked)
        {
            return false;
        }

        return device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out position) &&
               device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation);
    }

    private static void ReadTrigger(UnityEngine.XR.InputDevice device, ref bool wasPressed, out bool pressedThisFrame)
    {
        bool isPressed = false;
        if (device.isValid)
        {
            if (!device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out isPressed) &&
                device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out float triggerValue))
            {
                isPressed = triggerValue >= 0.75f;
            }
        }

        pressedThisFrame = isPressed && !wasPressed;
        wasPressed = isPressed;
    }

    private bool TryFindGroundPoint(Ray ray, out RaycastHit groundHit)
    {
        RaycastHit[] hits = Physics.RaycastAll(ray, maximumDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider == walkableGround && hits[i].normal.y > 0.6f)
            {
                groundHit = hits[i];
                return true;
            }
        }

        groundHit = default;
        return false;
    }

    private void TeleportTo(Vector3 destination)
    {
        if (originRoot == null || headCamera == null)
            return;

        Vector3 translation = destination - headCamera.transform.position;
        translation.y = 0f;

        CharacterController controller = originRoot.GetComponent<CharacterController>();
        bool wasEnabled = controller != null && controller.enabled;
        if (wasEnabled)
            controller.enabled = false;

        originRoot.position += translation;
        Physics.SyncTransforms();

        if (wasEnabled)
            controller.enabled = true;
    }

    private void CreateVisuals()
    {
        rayMaterial = new Material(Shader.Find("Sprites/Default"))
        {
            color = new Color(0.1f, 0.9f, 1f, 1f)
        };

        GameObject lineObject = new GameObject("Ground Teleport Ray");
        lineObject.transform.SetParent(transform, false);
        teleportLine = lineObject.AddComponent<LineRenderer>();
        teleportLine.useWorldSpace = true;
        teleportLine.positionCount = 2;
        teleportLine.startWidth = 0.015f;
        teleportLine.endWidth = 0.01f;
        teleportLine.material = rayMaterial;
        teleportLine.numCapVertices = 4;
        teleportLine.enabled = false;

        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = "Ground Teleport Target";
        marker.transform.SetParent(transform, true);
        marker.transform.localScale = new Vector3(0.34f, 0.012f, 0.34f);
        Collider markerCollider = marker.GetComponent<Collider>();
        if (markerCollider != null)
            Destroy(markerCollider);
        marker.GetComponent<Renderer>().material = rayMaterial;
        marker.SetActive(false);
        reticle = marker.transform;
    }

    private void SetVisible(bool visible)
    {
        if (teleportLine != null)
            teleportLine.enabled = visible;
        if (reticle != null && reticle.gameObject.activeSelf != visible)
            reticle.gameObject.SetActive(visible);
    }
}
