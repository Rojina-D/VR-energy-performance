using UnityEngine;

/// <summary>
/// Attach this to the root GameObject of the player.
/// Works with a CharacterController, a Rigidbody, or a simple Transform-based controller.
/// </summary>
public class PlayerTeleporter : MonoBehaviour
{
    private CharacterController characterController;
    private Rigidbody playerRigidbody;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        playerRigidbody = GetComponent<Rigidbody>();
    }

    public void TeleportTo(Transform destination)
    {
        if (destination == null)
        {
            Debug.LogWarning("PlayerTeleporter: destination is missing.");
            return;
        }

        // Disable the CharacterController while changing the player's position.
        bool controllerWasEnabled =
            characterController != null && characterController.enabled;

        if (controllerWasEnabled)
        {
            characterController.enabled = false;
        }

        transform.SetPositionAndRotation(
            destination.position,
            destination.rotation
        );

        // Stop existing Rigidbody movement, if the player uses a Rigidbody.
        if (playerRigidbody != null)
        {
            playerRigidbody.linearVelocity = Vector3.zero;
            playerRigidbody.angularVelocity = Vector3.zero;
            playerRigidbody.position = destination.position;
            playerRigidbody.rotation = destination.rotation;
        }

        Physics.SyncTransforms();

        if (controllerWasEnabled)
        {
            characterController.enabled = true;
        }
    }
}
