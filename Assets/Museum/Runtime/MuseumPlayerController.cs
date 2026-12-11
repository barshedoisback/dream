using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>First-person WASD movement and mouse look using the Input System.</summary>
[RequireComponent(typeof(CharacterController))]
public class MuseumPlayerController : MonoBehaviour
{
    [SerializeField] Transform cameraPivot;
    [SerializeField] float walkSpeed = 2.6f;
    [SerializeField] float runSpeed = 4.4f;
    [SerializeField] float lookSensitivity = 0.09f;
    [SerializeField] float gravity = 18f;

    CharacterController controller;
    float pitch;
    float verticalVelocity;

    /// <summary>Mouse look speed. The settings menu changes it.</summary>
    public float LookSensitivity { get { return lookSensitivity; } set { lookSensitivity = value; } }

    void Awake() { controller = GetComponent<CharacterController>(); }
    void OnEnable() { SetCursor(true); }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null || mouse == null) return;

        if (keyboard.escapeKey.wasPressedThisFrame) SetCursor(false);
        if (mouse.leftButton.wasPressedThisFrame) SetCursor(true);

        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Vector2 look = mouse.delta.ReadValue() * lookSensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -82f, 82f);
            cameraPivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
        }

        Vector2 move = Vector2.zero;
        if (keyboard.wKey.isPressed) move.y += 1f;
        if (keyboard.sKey.isPressed) move.y -= 1f;
        if (keyboard.dKey.isPressed) move.x += 1f;
        if (keyboard.aKey.isPressed) move.x -= 1f;
        move = Vector2.ClampMagnitude(move, 1f);

        float speed = keyboard.leftShiftKey.isPressed ? runSpeed : walkSpeed;
        Vector3 velocity = (transform.right * move.x + transform.forward * move.y) * speed;
        verticalVelocity = controller.isGrounded ? -2f : verticalVelocity - gravity * Time.deltaTime;
        velocity.y = verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    static void SetCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
