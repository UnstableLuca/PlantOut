using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class GridInput : MonoBehaviour
{
    [SerializeField] private Camera sceneCamera;
    [SerializeField] private float groundHeight = 0f; // Altura Y de tu suelo

    public event Action OnClicked;
    public event Action OnExit;

    private Vector3 lastPosition;

    private void Update()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            OnClicked?.Invoke();

        if ((Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
            (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame))
            OnExit?.Invoke();
    }

    public Vector3 GetSelectedPosition()
    {
        if (Mouse.current == null || sceneCamera == null) return lastPosition;

        Vector2 mouseScreenPos = Mouse.current.position.ReadValue();
        Ray ray = sceneCamera.ScreenPointToRay(mouseScreenPos);

        // Plano matemático invisible a la altura del suelo: el ratón SIEMPRE se mueve fluido
        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, groundHeight, 0f));

        if (groundPlane.Raycast(ray, out float enter))
        {
            lastPosition = ray.GetPoint(enter);
        }

        return lastPosition;
    }

    public bool IsPointerOverUI()
        => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
}
