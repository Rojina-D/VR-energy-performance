using UnityEngine;

/// <summary>
/// Attach this to an empty GameObject placed where the player should arrive.
/// The GameObject's position and rotation define the arrival position and facing direction.
/// </summary>
public class TeleportDestination : MonoBehaviour
{
    [SerializeField] private string destinationName = "Destination";

    public string DestinationName
    {
        get
        {
            return string.IsNullOrWhiteSpace(destinationName)
                ? gameObject.name
                : destinationName;
        }
    }
}
