using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public sealed class ShadowEscapePrototype : MonoBehaviour
{
    private const int CellCount = 9;
    private const int GridSize = CellCount * 2 + 1;
    private const float CellSize = 3f;
    private const float WallHeight = 3f;
    private const int KeyCount = 3;

    private readonly List<Transform> keys = new List<Transform>();
    private Transform mazeRoot;
    private Transform player;
    private CharacterController characterController;
    private Camera playerCamera;
    private Transform cameraTransform;
    private BoxCollider exitCollider;
    private Renderer exitRenderer;
    private Material exitLockedMaterial;
    private Material exitOpenMaterial;
    private int collectedKeys;
    private float verticalVelocity;
    private float cameraPitch;
    private bool hasWon;
    private string statusMessage;
    private float statusMessageUntil;

    private Material wallMaterial;
    private Material floorMaterial;
    private Material trimMaterial;
    private Material keyMaterial;
    private Material portalMaterial;

    private void Awake()
    {
        BuildMaterials();
        BuildMaze();
        ConfigureLighting();
        CreatePlayer();
        CreateKeys();
        CreateExit();
        LockCursor();
    }

    private void Update()
    {
        if (Keyboard.current == null || player == null)
            return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
            UnlockCursor();
        else if (Mouse.current != null &&
                 Mouse.current.leftButton.wasPressedThisFrame &&
                 Cursor.lockState != CursorLockMode.Locked)
            LockCursor();

        if (Keyboard.current.rKey.wasPressedThisFrame)
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return;
        }

        if (hasWon)
            return;

        MovePlayer();
        CollectNearbyKeys();
        UpdateExit();
    }

    private void OnGUI()
    {
        GUI.Box(new Rect(16, 16, 270, 104), GUIContent.none);
        GUI.Label(new Rect(30, 25, 240, 26), "SHADOW ESCAPE");
        GUI.Label(new Rect(30, 52, 240, 22), "Celesat: " + collectedKeys + " / " + KeyCount);
        GUI.Label(new Rect(30, 76, 240, 22), "WASD leviz  |  Mouse shiko  |  Shift vrapo");
        GUI.Label(new Rect(30, 99, 240, 22), "R rinis nivelin  |  Esc liron kursorin");

        if (Cursor.lockState == CursorLockMode.Locked && !hasWon)
        {
            GUI.Label(new Rect(Screen.width / 2f - 5, Screen.height / 2f - 10, 20, 20), "+");
        }

        if (!string.IsNullOrEmpty(statusMessage) && Time.time < statusMessageUntil)
        {
            GUI.Box(new Rect(Screen.width / 2f - 160, 24, 320, 38), statusMessage);
        }

        if (hasWon)
        {
            GUI.Box(new Rect(Screen.width / 2f - 180, Screen.height / 2f - 55, 360, 110), GUIContent.none);
            GUI.Label(new Rect(Screen.width / 2f - 150, Screen.height / 2f - 35, 300, 30), "DOLA U GJET! NIVELI U KALUA");
            GUI.Label(new Rect(Screen.width / 2f - 120, Screen.height / 2f + 3, 240, 24), "Shtyp R per te luajtur perseri");
        }
    }

    private void BuildMaterials()
    {
        wallMaterial = CreateMaterial("Wall", new Color(0.13f, 0.16f, 0.22f));
        floorMaterial = CreateMaterial("Floor", new Color(0.055f, 0.07f, 0.095f));
        trimMaterial = CreateMaterial("Stone trim", new Color(0.22f, 0.27f, 0.34f));
        keyMaterial = CreateMaterial("Key glow", new Color(1f, 0.65f, 0.08f), new Color(1f, 0.42f, 0.025f));
        portalMaterial = CreateMaterial("Exit portal", new Color(0.65f, 0.08f, 0.12f), new Color(0.8f, 0.015f, 0.025f));
        exitLockedMaterial = portalMaterial;
        exitOpenMaterial = CreateMaterial("Open exit", new Color(0.08f, 0.9f, 0.45f), new Color(0.02f, 1f, 0.24f));
    }

    private void BuildMaze()
    {
        var open = GenerateMaze();
        var center = (GridSize - 1) * CellSize * 0.5f;
        mazeRoot = new GameObject("Generated Maze").transform;

        var floor = CreatePrimitive("Maze Floor", PrimitiveType.Cube, mazeRoot);
        floor.transform.position = new Vector3(center, -0.15f, center);
        floor.transform.localScale = new Vector3(GridSize * CellSize, 0.3f, GridSize * CellSize);
        floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;

        for (var z = 0; z < GridSize; z++)
        {
            for (var x = 0; x < GridSize; x++)
            {
                if (open[x, z])
                    continue;

                var wall = CreatePrimitive("Maze Wall", PrimitiveType.Cube, mazeRoot);
                wall.transform.position = new Vector3(x * CellSize, WallHeight * 0.5f, z * CellSize);
                wall.transform.localScale = new Vector3(CellSize, WallHeight, CellSize);
                wall.GetComponent<Renderer>().sharedMaterial = wallMaterial;
            }
        }

        for (var i = 0; i < CellCount; i++)
        {
            var x = 1 + i * 2;
            AddWallTrim(x, 1);
        }
    }

    private bool[,] GenerateMaze()
    {
        var open = new bool[GridSize, GridSize];
        var visited = new bool[CellCount, CellCount];
        var cells = new List<Vector2Int>();
        var stack = new Stack<Vector2Int>();
        var random = new System.Random(271828);
        var start = new Vector2Int(0, 0);

        visited[start.x, start.y] = true;
        open[1, 1] = true;
        cells.Add(start);
        stack.Push(start);

        var directions = new[]
        {
            new Vector2Int(1, 0),
            new Vector2Int(-1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(0, -1)
        };

        while (stack.Count > 0)
        {
            var current = stack.Peek();
            var options = new List<Vector2Int>();
            foreach (var direction in directions)
            {
                var next = current + direction;
                if (next.x >= 0 && next.x < CellCount &&
                    next.y >= 0 && next.y < CellCount &&
                    !visited[next.x, next.y])
                    options.Add(direction);
            }

            if (options.Count == 0)
            {
                stack.Pop();
                continue;
            }

            var chosen = options[random.Next(options.Count)];
            var nextCell = current + chosen;
            var currentGridX = 1 + current.x * 2;
            var currentGridZ = 1 + current.y * 2;
            var nextGridX = 1 + nextCell.x * 2;
            var nextGridZ = 1 + nextCell.y * 2;

            open[nextGridX, nextGridZ] = true;
            open[(currentGridX + nextGridX) / 2, (currentGridZ + nextGridZ) / 2] = true;
            visited[nextCell.x, nextCell.y] = true;
            cells.Add(nextCell);
            stack.Push(nextCell);
        }

        keyCells = new Vector2Int[KeyCount];
        for (var i = 0; i < KeyCount; i++)
        {
            var cell = cells[(i + 1) * cells.Count / (KeyCount + 1)];
            keyCells[i] = new Vector2Int(1 + cell.x * 2, 1 + cell.y * 2);
        }

        return open;
    }

    private Vector2Int[] keyCells;

    private void AddWallTrim(int x, int z)
    {
        var trim = CreatePrimitive("Wall trim", PrimitiveType.Cube, mazeRoot);
        trim.transform.position = new Vector3(x * CellSize, WallHeight + 0.08f, z * CellSize);
        trim.transform.localScale = new Vector3(CellSize, 0.16f, CellSize);
        trim.GetComponent<Renderer>().sharedMaterial = trimMaterial;
    }

    private void ConfigureLighting()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.13f, 0.16f, 0.23f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(0.035f, 0.045f, 0.07f);
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.018f;

        var directionalLight = GetComponent<Light>();
        if (directionalLight != null)
        {
            directionalLight.color = new Color(0.55f, 0.65f, 1f);
            directionalLight.intensity = 0.35f;
        }
    }

    private void CreatePlayer()
    {
        playerCamera = Camera.main;
        if (playerCamera == null)
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            playerCamera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
        }

        var playerObject = new GameObject("Explorer");
        playerObject.transform.position = GridToWorld(1, 1);
        characterController = playerObject.AddComponent<CharacterController>();
        characterController.height = 1.8f;
        characterController.radius = 0.38f;
        characterController.center = new Vector3(0f, 0.9f, 0f);
        characterController.stepOffset = 0.25f;
        characterController.skinWidth = 0.06f;
        player = playerObject.transform;

        cameraTransform = playerCamera.transform;
        cameraTransform.SetParent(player, false);
        cameraTransform.localPosition = new Vector3(0f, 1.62f, 0f);
        cameraTransform.localRotation = Quaternion.identity;
        playerCamera.fieldOfView = 76f;

        var flashlightObject = new GameObject("Flashlight");
        flashlightObject.transform.SetParent(cameraTransform, false);
        flashlightObject.transform.localPosition = Vector3.zero;
        var flashlight = flashlightObject.AddComponent<Light>();
        flashlight.type = LightType.Spot;
        flashlight.color = new Color(0.72f, 0.82f, 1f);
        flashlight.intensity = 12f;
        flashlight.range = 18f;
        flashlight.spotAngle = 78f;
        flashlight.shadows = LightShadows.Soft;
    }

    private void CreateKeys()
    {
        for (var i = 0; i < keyCells.Length; i++)
        {
            var key = CreatePrimitive("Key " + (i + 1), PrimitiveType.Sphere, mazeRoot);
            key.transform.position = GridToWorld(keyCells[i].x, keyCells[i].y) + Vector3.up * 0.8f;
            key.transform.localScale = Vector3.one * 0.5f;
            key.GetComponent<Renderer>().sharedMaterial = keyMaterial;
            key.GetComponent<Collider>().enabled = false;
            keys.Add(key.transform);
        }
    }

    private void CreateExit()
    {
        var exitCell = GridSize - 2;
        var exitPosition = GridToWorld(exitCell, exitCell);

        var frameRoot = new GameObject("Exit Frame").transform;
        frameRoot.SetParent(mazeRoot, false);
        frameRoot.position = exitPosition;
        CreateExitFramePart(frameRoot, new Vector3(-1.05f, 1.2f, 0f), new Vector3(0.22f, 2.4f, 0.22f));
        CreateExitFramePart(frameRoot, new Vector3(1.05f, 1.2f, 0f), new Vector3(0.22f, 2.4f, 0.22f));
        CreateExitFramePart(frameRoot, new Vector3(0f, 2.28f, 0f), new Vector3(2.32f, 0.22f, 0.22f));

        var portal = CreatePrimitive("Locked Exit", PrimitiveType.Cube, frameRoot);
        portal.transform.localPosition = new Vector3(0f, 1.18f, 0f);
        portal.transform.localScale = new Vector3(1.8f, 2.05f, 0.18f);
        exitCollider = portal.GetComponent<BoxCollider>();
        exitRenderer = portal.GetComponent<Renderer>();
        exitRenderer.sharedMaterial = exitLockedMaterial;
    }

    private void CreateExitFramePart(Transform parent, Vector3 localPosition, Vector3 scale)
    {
        var part = CreatePrimitive("Exit Frame", PrimitiveType.Cube, parent);
        part.transform.localPosition = localPosition;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = trimMaterial;
    }

    private void MovePlayer()
    {
        if (Cursor.lockState == CursorLockMode.Locked && Mouse.current != null)
        {
            var mouseDelta = Mouse.current.delta.ReadValue();
            player.Rotate(Vector3.up, mouseDelta.x * 0.12f);
            cameraPitch = Mathf.Clamp(cameraPitch - mouseDelta.y * 0.12f, -82f, 82f);
            cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        }

        var keyboard = Keyboard.current;
        var forward = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1f : 0f) -
                      (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1f : 0f);
        var sideways = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1f : 0f) -
                       (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1f : 0f);
        var direction = (player.forward * forward + player.right * sideways).normalized;
        var speed = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed ? 7f : 4.5f;

        if (characterController.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -1f;
        verticalVelocity += Physics.gravity.y * Time.deltaTime;
        characterController.Move((direction * speed + Vector3.up * verticalVelocity) * Time.deltaTime);
    }

    private void CollectNearbyKeys()
    {
        for (var i = keys.Count - 1; i >= 0; i--)
        {
            var key = keys[i];
            if (key == null)
            {
                keys.RemoveAt(i);
                continue;
            }

            key.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);
            if (Vector3.Distance(player.position, key.position) > 1.25f)
                continue;

            Destroy(key.gameObject);
            keys.RemoveAt(i);
            collectedKeys++;
            ShowStatus("Celesi u mblodh!");
        }
    }

    private void UpdateExit()
    {
        var unlocked = collectedKeys >= KeyCount;
        exitCollider.enabled = !unlocked;
        exitRenderer.sharedMaterial = unlocked ? exitOpenMaterial : exitLockedMaterial;

        var exitPosition = GridToWorld(GridSize - 2, GridSize - 2);
        if (Vector3.Distance(player.position, exitPosition) > 1.8f)
            return;

        if (unlocked)
        {
            hasWon = true;
            UnlockCursor();
        }
        else if (Time.time >= statusMessageUntil)
        {
            ShowStatus("Dalja eshte e mbyllur. Gjej te gjitha celesat!");
        }
    }

    private void ShowStatus(string message)
    {
        statusMessage = message;
        statusMessageUntil = Time.time + 2.5f;
    }

    private void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private Vector3 GridToWorld(int x, int z)
    {
        return new Vector3(x * CellSize, 0f, z * CellSize);
    }

    private GameObject CreatePrimitive(string name, PrimitiveType type, Transform parent)
    {
        var gameObject = GameObject.CreatePrimitive(type);
        gameObject.name = name;
        gameObject.transform.SetParent(parent, true);
        return gameObject;
    }

    private Material CreateMaterial(string name, Color color, Color? emission = null)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");
        if (shader == null)
            throw new InvalidOperationException("No supported 3D material shader is available.");

        var material = new Material(shader)
        {
            name = name,
            color = color
        };

        if (emission.HasValue && material.HasProperty("_EmissionColor"))
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission.Value);
        }

        return material;
    }
}
