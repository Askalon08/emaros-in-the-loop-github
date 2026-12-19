using UnityEngine;
using UnityEngine.InputSystem;

public class Kamera_Orbit : MonoBehaviour
{
    [SerializeField] private Transform zentrum;
    [SerializeField] private float geschwindigkeit = 60f;

    private void Update()
    {
        if (zentrum == null || Keyboard.current == null) return;
        float richtung = 0f;
        if (Keyboard.current.rightArrowKey.isPressed) richtung += 1f;
        if (Keyboard.current.leftArrowKey.isPressed) richtung -= 1f;
        if (richtung != 0f) transform.RotateAround(zentrum.position, Vector3.up, richtung * geschwindigkeit * Time.deltaTime);
    }
}
