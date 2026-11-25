using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Attach this to each teleport platform.
/// The platform's trigger detects the player. While standing on it:
/// Q = next destination, R = previous destination, E = teleport.
/// </summary>
[RequireComponent(typeof(Collider))]
public class TeleportPlatform : MonoBehaviour
{
    [Header("Destinations")]
    [SerializeField]
    private List<TeleportDestination> destinations =
        new List<TeleportDestination>();

    [Header("Keyboard Controls")]
    [SerializeField] private KeyCode nextDestinationKey = KeyCode.Q;
    [SerializeField] private KeyCode previousDestinationKey = KeyCode.R;
    [SerializeField] private KeyCode teleportKey = KeyCode.E;

    [Header("Prompt")]
    [SerializeField] private bool showPrompt = true;
    [SerializeField] private string platformTitle = "TELEPORTATION STATION";

    private PlayerTeleporter playerOnPlatform;
    private int selectedDestinationIndex;

    private void Reset()
    {
        Collider platformCollider = GetComponent<Collider>();
        platformCollider.isTrigger = true;

        // Trigger events require a Rigidbody on at least one of the two objects.
        // A kinematic Rigidbody on the platform is a simple reliable setup.
        Rigidbody body = GetComponent<Rigidbody>();
        if (body == null)
        {
            body = gameObject.AddComponent<Rigidbody>();
        }

        body.isKinematic = true;
        body.useGravity = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        TryRegisterPlayer(other);
    }

    private void OnTriggerStay(Collider other)
    {
        // Also check while inside the trigger. This supports player setups
        // where the collider entering the trigger is on a child object.
        TryRegisterPlayer(other);
    }

    private void OnTriggerExit(Collider other)
    {
        PlayerTeleporter exitingPlayer =
            other.GetComponentInParent<PlayerTeleporter>();

        if (exitingPlayer != null && exitingPlayer == playerOnPlatform)
        {
            playerOnPlatform = null;
        }
    }

    private void TryRegisterPlayer(Collider other)
    {
        PlayerTeleporter foundPlayer =
            other.GetComponentInParent<PlayerTeleporter>();

        if (foundPlayer != null)
        {
            playerOnPlatform = foundPlayer;
        }
    }

    private void Update()
    {
        if (playerOnPlatform == null)
        {
            return;
        }

        // Remove missing destinations from consideration by checking the
        // selected entry before using it. Empty entries are skipped below.
        if (destinations.Count == 0)
        {
            return;
        }

        if (Input.GetKeyDown(nextDestinationKey))
        {
            MoveSelection(1);
        }

        if (Input.GetKeyDown(previousDestinationKey))
        {
            MoveSelection(-1);
        }

        if (Input.GetKeyDown(teleportKey))
        {
            TeleportToSelectedDestination();
        }
    }

    private void MoveSelection(int direction)
    {
        if (destinations.Count == 0)
        {
            return;
        }

        int startIndex = selectedDestinationIndex;

        for (int i = 0; i < destinations.Count; i++)
        {
            selectedDestinationIndex += direction;

            if (selectedDestinationIndex >= destinations.Count)
            {
                selectedDestinationIndex = 0;
            }
            else if (selectedDestinationIndex < 0)
            {
                selectedDestinationIndex = destinations.Count - 1;
            }

            if (destinations[selectedDestinationIndex] != null)
            {
                return;
            }
        }

        selectedDestinationIndex = startIndex;
    }

    private void TeleportToSelectedDestination()
    {
        if (selectedDestinationIndex < 0 ||
            selectedDestinationIndex >= destinations.Count)
        {
            return;
        }

        TeleportDestination destination =
            destinations[selectedDestinationIndex];

        if (destination == null)
        {
            Debug.LogWarning(
                name + ": The selected destination slot is empty."
            );
            return;
        }

        PlayerTeleporter playerToMove = playerOnPlatform;

        // Clear this platform's player reference before moving.
        playerOnPlatform = null;

        playerToMove.TeleportTo(destination.transform);
    }

    private void OnGUI()
    {
        if (!showPrompt || playerOnPlatform == null)
        {
            return;
        }

        if (destinations.Count == 0)
        {
            DrawMessage("No destinations assigned to this platform.");
            return;
        }

        TeleportDestination destination = null;

        if (selectedDestinationIndex >= 0 &&
            selectedDestinationIndex < destinations.Count)
        {
            destination = destinations[selectedDestinationIndex];
        }

        if (destination == null)
        {
            DrawMessage("Selected destination is empty. Check the Inspector.");
            return;
        }

        float width = 390f;
        float height = 125f;
        float x = (Screen.width - width) / 2f;
        float y = Screen.height - height - 35f;

        GUI.Box(new Rect(x, y, width, height), platformTitle);

        GUI.Label(
            new Rect(x + 15f, y + 30f, width - 30f, 25f),
            "Destination: " + destination.DestinationName
        );

        GUI.Label(
            new Rect(x + 15f, y + 55f, width - 30f, 22f),
            "Q: Next     R: Previous"
        );

        GUI.Label(
            new Rect(x + 15f, y + 80f, width - 30f, 22f),
            "E: Teleport"
        );
    }

    private void DrawMessage(string message)
    {
        float width = 390f;
        float height = 75f;
        float x = (Screen.width - width) / 2f;
        float y = Screen.height - height - 35f;

        GUI.Box(new Rect(x, y, width, height), platformTitle);
        GUI.Label(
            new Rect(x + 15f, y + 30f, width - 30f, 25f),
            message
        );
    }
}
