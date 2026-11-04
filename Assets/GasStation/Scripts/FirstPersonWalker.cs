using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>Player movement and camera. WASD move, mouse look, Shift run, Space jump, V switch camera, C switch character.
/// The body turns toward its direction of travel while the camera stays free, so one forward walk cycle covers every direction.</summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonWalker : MonoBehaviour
{
    public Transform eye;
    public GameObject[] characters;
    public float[] heights = { 1.78f, 1.67f };
    public float walkSpeed = 2.865f;
    public float runSpeed = 5.763225f;
    public float jumpHeight = .8f;
    public float gravity = -14f;
    public float lookSensitivity = .09f;
    public float thirdPersonDistance = 3.1f;
    public float turnSpeed = 620f;
    public bool thirdPerson = true;
    [HideInInspector] public bool inputLocked;
    [HideInInspector] public float testSpeed = -1f;   // lets checks hold a gait without keyboard input
    [HideInInspector] public bool flying;
    public bool NoClip { get; private set; }
    const float FlyBoost = 2f, FlyRunBoost = 4f, FlyClimb = 6f;

    CharacterController controller;
    float yaw, pitch = 6f, verticalSpeed, airTime;
    int active;
    Vector3 spawn, moveVelocity;
    Animator[] animators;
    static readonly int SpeedParam = Animator.StringToHash("Speed");
    static readonly int AirParam = Animator.StringToHash("InAir");
    static readonly int HoldParam = Animator.StringToHash("Hold");
    bool cursorFree;

    /// <summary>Current ground speed in metres per second.</summary>
    public float Speed { get; private set; }
    public Animator ActiveAnimator => animators != null && animators.Length > active ? animators[active] : null;
    public Transform ActiveBody => characters != null && characters.Length > active ? characters[active].transform : null;

    public const int InteriorLayer = 8;
    const float InteriorDrawDistance = 70f;

    void Awake()
    {
        var cam = eye.GetComponent<Camera>();
        if (cam != null)
        {
            var cull = new float[32];
            cull[InteriorLayer] = InteriorDrawDistance;
            cam.layerCullDistances = cull;
        }
        controller = GetComponent<CharacterController>();
        spawn = transform.position;
        yaw = transform.eulerAngles.y;
        animators = new Animator[characters.Length];
        for (int i = 0; i < characters.Length; i++) animators[i] = characters[i].GetComponent<Animator>();
        transform.rotation = Quaternion.identity;
        Select(0);
        foreach (var c in characters) c.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    void OnEnable() => ApplyCursor();

    /// <summary>No-clip passes through everything, so it always flies; the controller is off because it is what collides.</summary>
    public void SetNoClip(bool on)
    {
        NoClip = on;
        controller.enabled = !on;
        if (on) flying = true;
    }

    public void SetCursorFree(bool free)
    {
        cursorFree = free;
        ApplyCursor();
    }

    void ApplyCursor()
    {
        Cursor.lockState = cursorFree ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = cursorFree;
    }

    public void Select(int index)
    {
        var old = ActiveBody;
        active = index;
        for (int i = 0; i < characters.Length; i++) characters[i].SetActive(i == active);
        if (old != null) characters[active].transform.rotation = old.rotation;
        if (controller != null && heights.Length > active)
        {
            controller.height = heights[active];
            controller.center = new Vector3(0f, heights[active] / 2f, 0f);
        }
        ApplyCameraMode();
    }

    void ApplyCameraMode()
    {
        // In first person the body still casts a shadow, but never blocks the view
        if (characters.Length <= active) return;
        foreach (var r in characters[active].GetComponentsInChildren<SkinnedMeshRenderer>())
            r.shadowCastingMode = thirdPerson ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        float x = 0f, z = 0f;
        bool run = false, jump = false;
        float climb = 0f;
        if (keyboard != null)
        {
            if (keyboard.escapeKey.wasPressedThisFrame && !inputLocked) SetCursorFree(true);
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !inputLocked) SetCursorFree(false);
            if (!inputLocked)
            {
                if (keyboard.vKey.wasPressedThisFrame) { thirdPerson = !thirdPerson; ApplyCameraMode(); }
                if (keyboard.cKey.wasPressedThisFrame && characters.Length > 1) Select((active + 1) % characters.Length);
                x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
                z = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
                run = keyboard.leftShiftKey.isPressed;
                jump = keyboard.spaceKey.wasPressedThisFrame;
                climb = (keyboard.spaceKey.isPressed ? 1f : 0f) - (keyboard.leftCtrlKey.isPressed ? 1f : 0f);
            }
        }
        if (mouse != null && !cursorFree && !inputLocked)
        {
            var delta = mouse.delta.ReadValue() * lookSensitivity;
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, -80f, 80f);
        }

        var flatYaw = Quaternion.Euler(0f, yaw, 0f);
        // Speeds are for the taller body; a shorter stride covers less ground, so her feet stay planted too
        var act = ActiveAnimator;
        float sizeScale = act != null && animators[0] != null && animators[0].humanScale > 0f ? act.humanScale / animators[0].humanScale : 1f;
        var wish = Vector3.ClampMagnitude(flatYaw * new Vector3(x, 0f, z), 1f) * (run ? runSpeed : walkSpeed) * sizeScale;
        if (testSpeed >= 0f) wish = flatYaw * Vector3.forward * testSpeed;
        if (flying) wish *= run ? FlyRunBoost : FlyBoost;
        moveVelocity = Vector3.MoveTowards(moveVelocity, wish, (wish.sqrMagnitude > moveVelocity.sqrMagnitude ? 18f : 24f) * Time.deltaTime);
        Speed = moveVelocity.magnitude;

        if (flying)
        {
            verticalSpeed = 0f;
            airTime = 0f;
            var drift = (moveVelocity + Vector3.up * climb * FlyClimb * (run ? FlyBoost : 1f)) * Time.deltaTime;
            if (NoClip) transform.position += drift;
            else controller.Move(drift);
        }
        else if (controller.isGrounded)
        {
            verticalSpeed = -2f;
            airTime = 0f;
            if (jump) { verticalSpeed = Mathf.Sqrt(2f * -gravity * jumpHeight); airTime = 1f; }
        }
        else airTime += Time.deltaTime;
        if (!flying)
        {
            verticalSpeed += gravity * Time.deltaTime;
            var step = testSpeed >= 0f ? Vector3.up * verticalSpeed : moveVelocity + Vector3.up * verticalSpeed;   // checks hold the gait on the spot
            controller.Move(step * Time.deltaTime);
        }

        var body = ActiveBody;
        if (body != null)
        {
            if (testSpeed < 0f && moveVelocity.sqrMagnitude > .04f)
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(moveVelocity), turnSpeed * Time.deltaTime);
            else if (!thirdPerson && testSpeed < 0f)
                body.rotation = flatYaw;
        }
        var anim = ActiveAnimator;
        if (anim != null)
        {
            anim.SetFloat(SpeedParam, Speed / sizeScale, .06f, Time.deltaTime);
            anim.SetBool(AirParam, airTime > .22f);
        }

        if (!NoClip && transform.position.y < -20f) // safety net if the player ever gets through the ground
        {
            controller.enabled = false;
            transform.position = spawn;
            controller.enabled = true;
        }
    }

    void LateUpdate()
    {
        float h = heights.Length > active ? heights[active] : 1.75f;
        var flatYaw = Quaternion.Euler(0f, yaw, 0f);
        var head = transform.position + Vector3.up * (h - .13f);
        var look = flatYaw * Quaternion.Euler(pitch, 0f, 0f);
        if (!thirdPerson)
        {
            eye.SetPositionAndRotation(head + flatYaw * Vector3.forward * .12f, look);
            return;
        }
        var shoulder = head + flatYaw * Vector3.right * .35f;
        var back = look * Vector3.back;
        float dist = thirdPersonDistance;
        if (Physics.SphereCast(shoulder, .18f, back, out var hit, dist, ~0, QueryTriggerInteraction.Ignore))
            dist = Mathf.Max(.3f, hit.distance - .05f);
        eye.SetPositionAndRotation(shoulder + back * dist, look);
    }
}
