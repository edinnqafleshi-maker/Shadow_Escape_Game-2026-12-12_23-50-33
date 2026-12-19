using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class ShadowEscapePrototype : MonoBehaviour
{
    private const int MaximumLevels = 100;
    private const int BaseCellCount = 7;
    private const int MaximumCellCount = 15;
    private const int LevelsPerMazeSize = 8;
    private const int MaximumTrapCount = 12;
    private const float CellSize = 3f;
    private const float WallHeight = 3f;
    private const int KeyCount = 3;
    private const int RelicCount = 3;
    private const int MaxHealth = 3;
    private static readonly Vector2Int[] GridDirections =
    {
        new Vector2Int(1, 0),
        new Vector2Int(-1, 0),
        new Vector2Int(0, 1),
        new Vector2Int(0, -1)
    };

    private readonly List<Transform> keys = new List<Transform>();
    private readonly List<Transform> relics = new List<Transform>();
    private readonly List<TrapHazard> traps = new List<TrapHazard>();
    private Transform mazeRoot;
    private Transform player;
    private Transform shadow;
    private CharacterController characterController;
    private Camera playerCamera;
    private Transform cameraTransform;
    private Light flashlight;
    private int playerCameraCullingMask;
    private BoxCollider exitCollider;
    private Renderer exitRenderer;
    private Material exitLockedMaterial;
    private Material exitOpenMaterial;
    private int collectedKeys;
    private float verticalVelocity;
    private float cameraPitch;
    private float nextDamageTime;
    private int playerHealth = MaxHealth;
    private bool[,] walkableCells;
    private Vector3 shadowTarget;
    private float nextShadowPathTime;
    private float nextShadowMessageTime;
    private string statusMessage;
    private float statusMessageUntil;

    private Material wallMaterial;
    private Material floorMaterial;
    private Material trimMaterial;
    private Material ceilingMaterial;
    private Material keyMaterial;
    private Material portalMaterial;
    private Material shadowMaterial;
    private Material shadowEyeMaterial;
    private Material trapSafeMaterial;
    private Material trapWarningMaterial;
    private Material trapActiveMaterial;
    private Material relicMaterial;
    private Material torchMaterial;
    private Texture2D wallTexture;
    private Texture2D floorTexture;
    private Texture2D wallNormalTexture;
    private Texture2D floorNormalTexture;
    private GUIStyle titleStyle;
    private GUIStyle subtitleStyle;
    private GUIStyle bodyStyle;
    private GUIStyle hudStyle;
    private GUIStyle buttonStyle;
    private Texture2D miniMapTexture;
    private bool flashlightOn = true;
    private bool showControls;
    private float levelTime;
    private float sprintStamina = 100f;
    private float damageFlashUntil;
    private int levelIndex = 1;
    private int cellCount;
    private int gridSize;
    private int trapCount;
    private int collectedRelics;
    private float shadowMoveSpeed;
    private string lossMessage;
    private int mazeGeneration;
    private Vector2Int[] keyCells;
    private Vector2Int[] relicCells;
    private bool[,] discoveredCells;

    private enum GameState
    {
        MainMenu,
        Playing,
        Paused,
        LevelComplete,
        GameComplete,
        GameOver
    }

    private GameState gameState = GameState.MainMenu;

    private void Awake()
    {
        BuildMaterials();
        ConfigureLighting();
        StartLevel();
        gameState = GameState.MainMenu;
        UnlockCursor();
    }

    private void OnDestroy()
    {
        if (miniMapTexture != null)
            Destroy(miniMapTexture);

        Destroy(wallMaterial);
        Destroy(floorMaterial);
        Destroy(trimMaterial);
        Destroy(ceilingMaterial);
        Destroy(keyMaterial);
        Destroy(portalMaterial);
        Destroy(exitOpenMaterial);
        Destroy(shadowMaterial);
        Destroy(shadowEyeMaterial);
        Destroy(trapSafeMaterial);
        Destroy(trapWarningMaterial);
        Destroy(trapActiveMaterial);
        Destroy(relicMaterial);
        Destroy(torchMaterial);
        Destroy(wallTexture);
        Destroy(floorTexture);
        Destroy(wallNormalTexture);
        Destroy(floorNormalTexture);
    }

    private void Update()
    {
        if (Keyboard.current == null || player == null)
            return;

        if (gameState == GameState.MainMenu)
        {
            if (Keyboard.current.enterKey.wasPressedThisFrame ||
                Keyboard.current.numpadEnterKey.wasPressedThisFrame)
                BeginGame();
            return;
        }

        if (gameState == GameState.Paused)
        {
            if (Keyboard.current.escapeKey.wasPressedThisFrame)
                ResumeGame();
            else if (Keyboard.current.rKey.wasPressedThisFrame)
                RestartCampaign();
            return;
        }

        if (gameState == GameState.LevelComplete ||
            gameState == GameState.GameComplete ||
            gameState == GameState.GameOver)
        {
            var pressedEnter = Keyboard.current.enterKey.wasPressedThisFrame ||
                               Keyboard.current.numpadEnterKey.wasPressedThisFrame;
            if (pressedEnter)
                ContinueAfterResults();
            else if (Keyboard.current.rKey.wasPressedThisFrame)
            {
                if (gameState == GameState.LevelComplete)
                    RestartLevel();
                else
                    RestartCampaign();
            }
            return;
        }

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            PauseGame();
            return;
        }

        if (Keyboard.current.rKey.wasPressedThisFrame)
        {
            RestartCampaign();
            return;
        }

        if (Keyboard.current.fKey.wasPressedThisFrame && flashlight != null)
            SetFlashlight(!flashlightOn);

        if (Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame &&
            Cursor.lockState != CursorLockMode.Locked)
            LockCursor();

        levelTime += Time.deltaTime;
        MovePlayer();
        if (flashlightOn)
            UpdateMiniMapExploration();
        CollectNearbyKeys();
        CollectNearbyRelics();
        UpdateTraps();
        if (gameState != GameState.Playing)
            return;
        UpdateExit();
        if (gameState != GameState.Playing)
            return;
        UpdateShadow();
    }

    private void OnGUI()
    {
        InitializeGuiStyles();

        if (gameState == GameState.Playing)
        {
            if (flashlightOn)
                DrawGameHud();
            else
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.blackTexture);
            return;
        }

        DrawMenuOverlay();
    }

    private void StartLevel()
    {
        if (mazeRoot != null)
            Destroy(mazeRoot.gameObject);

        keys.Clear();
        relics.Clear();
        traps.Clear();
        shadow = null;
        exitCollider = null;
        exitRenderer = null;
        var mazeSizeStep = (levelIndex - 1) / LevelsPerMazeSize;
        cellCount = Mathf.Min(BaseCellCount + mazeSizeStep * 2, MaximumCellCount);
        gridSize = cellCount * 2 + 1;
        trapCount = Mathf.Min(3 + (levelIndex - 1) / 10, MaximumTrapCount);
        shadowMoveSpeed = Mathf.Min(3.4f + (levelIndex - 1) * 0.035f, 6.2f);
        discoveredCells = new bool[gridSize, gridSize];
        collectedKeys = 0;
        collectedRelics = 0;
        playerHealth = MaxHealth;
        sprintStamina = 100f;
        verticalVelocity = 0f;
        cameraPitch = 0f;
        levelTime = 0f;
        nextDamageTime = 0f;
        nextShadowPathTime = 0f;
        nextShadowMessageTime = 0f;
        damageFlashUntil = 0f;
        statusMessage = string.Empty;

        BuildMaze();
        BuildMiniMapTexture();
        if (player == null)
        {
            CreatePlayer();
        }
        else
        {
            characterController.enabled = false;
            player.position = GridToWorld(1, 1);
            player.rotation = Quaternion.identity;
            characterController.enabled = true;
            cameraTransform.localPosition = new Vector3(0f, 1.62f, 0f);
            cameraTransform.localRotation = Quaternion.identity;
            SetFlashlight(true);
        }

        CreateKeys();
        CreateRelics();
        CreateExit();
        CreateShadow();
        CreateTraps();
        BuildMazeDecor();
        UpdateMiniMapExploration();
    }

    private void BeginGame()
    {
        gameState = GameState.Playing;
        LockCursor();
        ShowStatus("Gjej tre celesat. Mblidh kristalet dhe dil!");
    }

    private void PauseGame()
    {
        gameState = GameState.Paused;
        UnlockCursor();
    }

    private void ResumeGame()
    {
        gameState = GameState.Playing;
        LockCursor();
    }

    private void RestartCampaign()
    {
        levelIndex = 1;
        StartLevel();
        gameState = GameState.Playing;
        LockCursor();
    }

    private void RestartLevel()
    {
        StartLevel();
        gameState = GameState.Playing;
        LockCursor();
    }

    private void ContinueAfterResults()
    {
        if (gameState == GameState.GameComplete)
        {
            RestartCampaign();
            return;
        }

        if (gameState == GameState.GameOver)
        {
            RestartCampaign();
            return;
        }

        levelIndex++;
        StartLevel();
        gameState = GameState.Playing;
        LockCursor();
        ShowStatus("Niveli " + levelIndex + ": hija eshte me e shpejte!");
    }

    private void InitializeGuiStyles()
    {
        if (titleStyle != null)
            return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 34,
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        titleStyle.normal.textColor = new Color(0.9f, 0.95f, 1f);

        subtitleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 16,
            wordWrap = true
        };
        subtitleStyle.normal.textColor = new Color(0.65f, 0.82f, 1f);

        bodyStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 14,
            wordWrap = true
        };
        bodyStyle.normal.textColor = new Color(0.84f, 0.87f, 0.92f);

        hudStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        hudStyle.normal.textColor = new Color(0.91f, 0.94f, 1f);

        buttonStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 16,
            fontStyle = FontStyle.Bold,
            fixedHeight = 42
        };
    }

    private void DrawGameHud()
    {
        GUI.Box(new Rect(18, 18, 340, 186), GUIContent.none);
        GUI.Label(new Rect(32, 24, 290, 28),
            "SHADOW ESCAPE  |  NIVELI " + levelIndex + " / " + MaximumLevels, hudStyle);
        GUI.Label(new Rect(32, 53, 290, 23), "Celesat: " + collectedKeys + " / " + KeyCount, hudStyle);
        GUI.Label(new Rect(32, 77, 290, 23), "Kristale: " + collectedRelics + " / " + RelicCount, hudStyle);
        GUI.Label(new Rect(32, 101, 290, 23), "Shendeti: " + new string('|', playerHealth) + new string('-', MaxHealth - playerHealth), hudStyle);
        GUI.Label(new Rect(32, 125, 290, 23), "Koha: " + FormatTime(levelTime) + "     Feneri: " + (flashlightOn ? "Ndezur" : "Fikur"), hudStyle);
        GUI.Label(new Rect(32, 150, 100, 21), "STAMINA", hudStyle);
        DrawBar(new Rect(116, 154, 204, 14), sprintStamina / 100f,
            new Color(0.22f, 0.82f, 0.72f));
        GUI.Label(new Rect(32, 171, 300, 22), "Shift vrapo  |  Space kerce  |  F feneri  |  Esc pauze", bodyStyle);
        DrawMiniMap();

        if (Cursor.lockState == CursorLockMode.Locked)
        {
            GUI.Label(new Rect(Screen.width / 2f - 9, Screen.height / 2f - 14, 20, 28), "+", titleStyle);
        }

        if (!string.IsNullOrEmpty(statusMessage) && levelTime < statusMessageUntil)
        {
            GUI.Box(new Rect(Screen.width / 2f - 220, 28, 440, 42), GUIContent.none);
            GUI.Label(new Rect(Screen.width / 2f - 210, 34, 420, 30), statusMessage, subtitleStyle);
        }

        if (levelTime < damageFlashUntil)
        {
            var alpha = Mathf.Clamp01((damageFlashUntil - levelTime) * 0.65f);
            GUI.color = new Color(0.8f, 0.03f, 0.02f, alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        if (shadow != null)
        {
            var distance = Vector3.Distance(player.position, shadow.position);
            if (distance < 12f)
            {
                var warningColor = distance < 5f ? new Color(1f, 0.22f, 0.18f) : new Color(1f, 0.67f, 0.32f);
                var previousColor = GUI.color;
                GUI.color = warningColor;
                GUI.Label(new Rect(Screen.width / 2f - 150, Screen.height - 66, 300, 26),
                    distance < 5f ? "HIJA ESHTE SHUME PRANE!" : "Degjon hapa pas vetes...", subtitleStyle);
                GUI.color = previousColor;
            }
        }
    }

    private void DrawBar(Rect rect, float value, Color color)
    {
        GUI.Box(rect, GUIContent.none);
        var fill = rect;
        fill.width = Mathf.Max(0f, (rect.width - 4f) * Mathf.Clamp01(value));
        fill.x += 2f;
        fill.y += 2f;
        fill.height -= 4f;
        GUI.color = color;
        GUI.DrawTexture(fill, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private void BuildMiniMapTexture()
    {
        if (miniMapTexture != null)
            Destroy(miniMapTexture);

        miniMapTexture = new Texture2D(gridSize, gridSize, TextureFormat.RGBA32, false)
        {
            name = "Maze Map",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color[gridSize * gridSize];
        for (var z = 0; z < gridSize; z++)
        {
            for (var x = 0; x < gridSize; x++)
            {
                var row = gridSize - 1 - z;
                pixels[row * gridSize + x] = discoveredCells[x, z]
                    ? walkableCells[x, z]
                        ? new Color(0.28f, 0.39f, 0.49f)
                        : new Color(0.035f, 0.055f, 0.08f)
                    : new Color(0.012f, 0.02f, 0.035f);
            }
        }

        miniMapTexture.SetPixels(pixels);
        miniMapTexture.Apply(false, false);
    }

    private void DrawMiniMap()
    {
        if (!flashlightOn || miniMapTexture == null || Screen.width < 900)
            return;

        var panel = new Rect(Screen.width - 210f, 18f, 192f, 210f);
        GUI.Box(panel, GUIContent.none);
        GUI.Label(new Rect(panel.x + 12f, panel.y + 8f, panel.width - 24f, 22f), "HARTA", hudStyle);
        var map = new Rect(panel.x + 14f, panel.y + 34f, 164f, 164f);
        GUI.DrawTexture(map, miniMapTexture, ScaleMode.StretchToFill);

        var exitCell = new Vector2Int(gridSize - 2, gridSize - 2);
        if (discoveredCells[exitCell.x, exitCell.y])
            DrawMapMarker(map, exitCell, new Color(0.15f, 1f, 0.48f));
        foreach (var key in keys)
        {
            if (key != null)
            {
                var cell = WorldToGrid(key.position);
                if (discoveredCells[cell.x, cell.y])
                    DrawMapMarker(map, cell, new Color(1f, 0.76f, 0.16f));
            }
        }

        foreach (var relic in relics)
        {
            if (relic != null)
            {
                var cell = WorldToGrid(relic.position);
                if (discoveredCells[cell.x, cell.y])
                    DrawMapMarker(map, cell, new Color(0.25f, 0.91f, 1f));
            }
        }

        if (shadow != null)
        {
            var shadowCell = WorldToGrid(shadow.position);
            if (discoveredCells[shadowCell.x, shadowCell.y])
                DrawMapMarker(map, shadowCell, new Color(1f, 0.2f, 0.18f));
        }
        DrawMapMarker(map, WorldToGrid(player.position), Color.white);
    }

    private void UpdateMiniMapExploration()
    {
        var center = WorldToGrid(player.position);
        var changed = false;
        for (var x = Mathf.Max(0, center.x - 2); x <= Mathf.Min(gridSize - 1, center.x + 2); x++)
        {
            for (var z = Mathf.Max(0, center.y - 2); z <= Mathf.Min(gridSize - 1, center.y + 2); z++)
            {
                if (Mathf.Abs(center.x - x) + Mathf.Abs(center.y - z) > 3 || discoveredCells[x, z])
                    continue;

                discoveredCells[x, z] = true;
                var color = walkableCells[x, z]
                    ? new Color(0.28f, 0.39f, 0.49f)
                    : new Color(0.035f, 0.055f, 0.08f);
                miniMapTexture.SetPixel(x, gridSize - 1 - z, color);
                changed = true;
            }
        }

        if (changed)
            miniMapTexture.Apply(false, false);
    }

    private void DrawMapMarker(Rect map, Vector2Int cell, Color color)
    {
        var size = Mathf.Clamp(map.width / gridSize * 0.72f, 4f, 9f);
        var marker = new Rect(
            map.x + (cell.x + 0.5f) * map.width / gridSize - size * 0.5f,
            map.y + (gridSize - cell.y - 0.5f) * map.height / gridSize - size * 0.5f,
            size,
            size);
        var previousColor = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(marker, Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    private Vector2Int WorldToGrid(Vector3 position)
    {
        return new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt(position.x / CellSize), 0, gridSize - 1),
            Mathf.Clamp(Mathf.RoundToInt(position.z / CellSize), 0, gridSize - 1));
    }

    private void DrawMenuOverlay()
    {
        GUI.color = new Color(0.015f, 0.025f, 0.05f, 0.84f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        var panelWidth = Mathf.Min(540f, Screen.width - 36f);
        var panelHeight = gameState == GameState.MainMenu && showControls ? 450f : 400f;
        var panel = new Rect(
            (Screen.width - panelWidth) * 0.5f,
            (Screen.height - panelHeight) * 0.5f,
            panelWidth,
            panelHeight);
        GUI.Box(panel, GUIContent.none);

        var contentWidth = panel.width - 56f;
        var left = panel.x + 28f;
        var title = "SHADOW ESCAPE";
        var subtitle = string.Empty;
        var description = string.Empty;
        var firstButton = string.Empty;
        var secondButton = string.Empty;

        switch (gameState)
        {
            case GameState.MainMenu:
                subtitle = "100 NIVELE. TRE CELESA. NJE HIJE QE TE GJURMON.";
                description = showControls
                    ? "WASD leviz  |  Mouse shiko  |  Shift vrapo\nSpace kerce  |  F ndiz/fik fenerin  |  Esc pauze\nMblidh 3 celesa per te hapur daljen.\nKristalet jane sekrete opsionale."
                    : "Eksploro korridoret, gjej celesat dhe arratisu.\nMblidh kristalet e lashta dhe mos lejo hijen te te kape.";
                firstButton = showControls ? "Luaj" : "Fillo lojen";
                secondButton = showControls ? "Mbyll udhezimet" : "Kontrollet";
                break;
            case GameState.Paused:
                title = "LOJA NE PAUZE";
                subtitle = "NIVELI " + levelIndex + " / " + MaximumLevels + "  |  KOHA " + FormatTime(levelTime);
                description = "Merr fryme. Hija pret ne erresire.";
                firstButton = "Vazhdo";
                secondButton = "Rifillo nivelin";
                break;
            case GameState.LevelComplete:
                title = "NIVELI " + levelIndex + " U KALUA";
                subtitle = "KOHA: " + FormatTime(levelTime) + "  |  KRISTALE: " + collectedRelics + " / " + RelicCount;
                description = levelIndex < MaximumLevels
                    ? "Porta tjeter te pret. Labirinti dhe rreziqet shtohen gradualisht."
                    : "Arrite ne fund te fushates. Edhe nje porte te ndan nga liria.";
                firstButton = levelIndex < MaximumLevels
                    ? "Vazhdo ne nivelin " + (levelIndex + 1)
                    : "Perfundo fushaten";
                secondButton = "Riluaj nivelin";
                break;
            case GameState.GameComplete:
                title = "U ARRATISE!";
                subtitle = "E KALOVE TE GJITHE LABIRINTIN";
                description = "I kalove te 100 nivelet dhe e mposhte hijen.\nKristale ne nivelin e fundit: " + collectedRelics + " / " + RelicCount;
                firstButton = "Luaj perseri";
                secondButton = "Kthehu te titulli";
                break;
            case GameState.GameOver:
                title = "ERRESIRA TE KAPI";
                subtitle = lossMessage;
                description = "Mblidh celesat, perdor sprintin me kujdes dhe shmang kurthet.";
                firstButton = "Provo perseri";
                secondButton = "Kthehu te titulli";
                break;
        }

        GUI.Label(new Rect(left, panel.y + 28f, contentWidth, 54f), title, titleStyle);
        GUI.Label(new Rect(left + 8f, panel.y + 91f, contentWidth - 16f, 42f), subtitle, subtitleStyle);
        GUI.Label(new Rect(left + 16f, panel.y + 142f, contentWidth - 32f, 86f), description, bodyStyle);

        var buttonRect = new Rect(left + 70f, panel.y + 245f, contentWidth - 140f, 42f);
        if (GUI.Button(buttonRect, firstButton, buttonStyle))
        {
            switch (gameState)
            {
                case GameState.MainMenu:
                    BeginGame();
                    break;
                case GameState.Paused:
                    ResumeGame();
                    break;
                case GameState.LevelComplete:
                    ContinueAfterResults();
                    break;
                case GameState.GameComplete:
                case GameState.GameOver:
                    RestartCampaign();
                    break;
            }
        }

        var secondRect = new Rect(buttonRect.x, buttonRect.y + 53f, buttonRect.width, buttonRect.height);
        if (GUI.Button(secondRect, secondButton, buttonStyle))
        {
            switch (gameState)
            {
                case GameState.MainMenu:
                    showControls = !showControls;
                    break;
                case GameState.Paused:
                    RestartLevel();
                    break;
                case GameState.GameComplete:
                case GameState.GameOver:
                    levelIndex = 1;
                    StartLevel();
                    gameState = GameState.MainMenu;
                    UnlockCursor();
                    break;
                case GameState.LevelComplete:
                    RestartLevel();
                    break;
            }
        }

        if (gameState == GameState.MainMenu || gameState == GameState.Paused)
        {
            GUI.Label(
                new Rect(left + 12f, panel.y + panel.height - 50f, contentWidth - 24f, 28f),
                gameState == GameState.MainMenu
                    ? "Nje aventure 3D me labirinte te krijuara per cdo udhetim."
                    : "Esc kthehet ne loje  |  R rifillon fushaten",
                bodyStyle);
        }
        else if (gameState == GameState.LevelComplete ||
                 gameState == GameState.GameComplete ||
                 gameState == GameState.GameOver)
        {
            var resultHint = gameState == GameState.LevelComplete
                ? "Enter vazhdon  |  R riluaj kete nivel"
                : "Enter ose R per te luajtur perseri";
            GUI.Label(
                new Rect(left + 12f, panel.y + panel.height - 50f, contentWidth - 24f, 28f),
                resultHint,
                bodyStyle);
        }
    }

    private string FormatTime(float seconds)
    {
        var totalSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return (totalSeconds / 60).ToString("00") + ":" + (totalSeconds % 60).ToString("00");
    }

    private void BuildMaterials()
    {
        wallMaterial = CreateMaterial("Weathered sandstone", Color.white);
        floorMaterial = CreateMaterial("Worn flagstone", Color.white);
        trimMaterial = CreateMaterial("Carved stone trim", new Color(0.52f, 0.49f, 0.43f));
        ceilingMaterial = CreateMaterial("Shadowed stone ceiling", new Color(0.32f, 0.35f, 0.4f));
        keyMaterial = CreateMaterial("Key", new Color(1f, 0.65f, 0.08f));
        portalMaterial = CreateMaterial("Exit portal", new Color(0.65f, 0.08f, 0.12f));
        exitLockedMaterial = portalMaterial;
        exitOpenMaterial = CreateMaterial("Open exit", new Color(0.08f, 0.9f, 0.45f));
        shadowMaterial = CreateMaterial("Shadow body", new Color(0.035f, 0.025f, 0.055f));
        shadowEyeMaterial = CreateMaterial("Shadow eyes", new Color(0.8f, 0.025f, 0.055f));
        trapSafeMaterial = CreateMaterial("Trap dormant", new Color(0.18f, 0.12f, 0.14f));
        trapWarningMaterial = CreateMaterial("Trap warning", new Color(1f, 0.35f, 0.04f));
        trapActiveMaterial = CreateMaterial("Trap active", new Color(1f, 0.06f, 0.035f));
        relicMaterial = CreateMaterial("Ancient crystal", new Color(0.08f, 0.82f, 1f));
        torchMaterial = CreateMaterial("Amber torch flame", new Color(1f, 0.48f, 0.16f));

        wallTexture = CreateMasonryTexture("Sandstone blocks", 128, 4,
            new Color(0.47f, 0.43f, 0.36f), new Color(0.22f, 0.21f, 0.2f), 317);
        floorTexture = CreateMasonryTexture("Worn floor tiles", 128, 4,
            new Color(0.38f, 0.4f, 0.4f), new Color(0.16f, 0.18f, 0.19f), 941);
        wallNormalTexture = CreateStoneNormalTexture("Sandstone normal", 128, 5.5f, 0.8f);
        floorNormalTexture = CreateStoneNormalTexture("Flagstone normal", 128, 7f, 1.05f);

        ApplyStoneSurface(wallMaterial, wallTexture, wallNormalTexture, 0.22f);
        ApplyStoneSurface(floorMaterial, floorTexture, floorNormalTexture, 0.16f);
        ApplyStoneSurface(ceilingMaterial, wallTexture, wallNormalTexture, 0.12f);
        ApplyStoneSurface(trimMaterial, wallTexture, wallNormalTexture, 0.28f);
    }

    private Texture2D CreateMasonryTexture(
        string textureName,
        int size,
        int blocksPerSide,
        Color stoneColor,
        Color mortarColor,
        int seed)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
        {
            name = textureName,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4
        };
        var blockSize = size / blocksPerSide;
        var random = new System.Random(seed);
        var blockShades = new float[blocksPerSide * blocksPerSide];
        for (var i = 0; i < blockShades.Length; i++)
            blockShades[i] = 0.78f + (float)random.NextDouble() * 0.34f;

        var pixels = new Color[size * size];
        for (var y = 0; y < size; y++)
        {
            var blockY = y / blockSize;
            var localY = y % blockSize;
            var rowOffset = blockY % 2 == 0 ? 0 : blockSize / 2;

            for (var x = 0; x < size; x++)
            {
                var shiftedX = (x + rowOffset) % size;
                var blockX = shiftedX / blockSize;
                var localX = shiftedX % blockSize;
                if (localX < 2 || localY < 2)
                {
                    pixels[y * size + x] = mortarColor;
                    continue;
                }

                var noise = Mathf.PerlinNoise(x * 0.075f + seed, y * 0.075f + seed);
                var shade = blockShades[blockY * blocksPerSide + blockX] *
                            (0.86f + noise * 0.25f);
                var color = stoneColor * shade;
                color.a = 1f;
                pixels[y * size + x] = color;
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(true, false);
        return texture;
    }

    private Texture2D CreateStoneNormalTexture(string textureName, int size, float detailScale, float strength)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
        {
            name = textureName,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4
        };
        var heights = new float[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
                heights[y * size + x] = Mathf.PerlinNoise(x * detailScale / size, y * detailScale / size);
        }

        var pixels = new Color[size * size];
        for (var y = 0; y < size; y++)
        {
            var previousY = (y + size - 1) % size;
            var nextY = (y + 1) % size;
            for (var x = 0; x < size; x++)
            {
                var previousX = (x + size - 1) % size;
                var nextX = (x + 1) % size;
                var horizontal = heights[y * size + nextX] - heights[y * size + previousX];
                var vertical = heights[nextY * size + x] - heights[previousY * size + x];
                var normal = new Vector3(-horizontal * strength, -vertical * strength, 1f).normalized;
                pixels[y * size + x] = new Color(
                    normal.x * 0.5f + 0.5f,
                    normal.y * 0.5f + 0.5f,
                    normal.z * 0.5f + 0.5f,
                    1f);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(true, false);
        return texture;
    }

    private void ApplyStoneSurface(Material material, Texture2D albedo, Texture2D normal, float smoothness)
    {
        var albedoProperty = material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
        if (material.HasProperty(albedoProperty))
            material.SetTexture(albedoProperty, albedo);

        if (material.HasProperty("_BumpMap"))
        {
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
        }

        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Metallic"))
            material.SetFloat("_Metallic", 0f);

        material.enableInstancing = true;
    }

    private void BuildMaze()
    {
        walkableCells = GenerateMaze();
        var center = (gridSize - 1) * CellSize * 0.5f;
        mazeRoot = new GameObject("Generated Maze").transform;

        var floor = CreatePrimitive("Maze Floor", PrimitiveType.Cube, mazeRoot);
        floor.transform.position = new Vector3(center, -0.15f, center);
        floor.transform.localScale = new Vector3(gridSize * CellSize, 0.3f, gridSize * CellSize);
        floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
        floorMaterial.mainTextureScale = Vector2.one * gridSize;

        var ceiling = CreatePrimitive("Maze Ceiling", PrimitiveType.Cube, mazeRoot);
        ceiling.transform.position = new Vector3(center, WallHeight + 0.18f, center);
        ceiling.transform.localScale = new Vector3(gridSize * CellSize, 0.36f, gridSize * CellSize);
        ceiling.GetComponent<Renderer>().sharedMaterial = ceilingMaterial;
        ceilingMaterial.mainTextureScale = Vector2.one * gridSize;

        for (var z = 0; z < gridSize; z++)
        {
            for (var x = 0; x < gridSize; x++)
            {
                if (walkableCells[x, z])
                    continue;

                var wall = CreatePrimitive("Maze Wall", PrimitiveType.Cube, mazeRoot);
                wall.transform.position = new Vector3(x * CellSize, WallHeight * 0.5f, z * CellSize);
                wall.transform.localScale = new Vector3(CellSize, WallHeight, CellSize);
                wall.GetComponent<Renderer>().sharedMaterial = wallMaterial;
            }
        }
    }

    private void BuildMazeDecor()
    {
        var directions = new[]
        {
            new Vector2Int(1, 0),
            new Vector2Int(-1, 0),
            new Vector2Int(0, 1),
            new Vector2Int(0, -1)
        };
        var torchCount = 0;

        for (var x = 1; x < gridSize - 1 && torchCount < 8; x += 2)
        {
            for (var z = 1; z < gridSize - 1 && torchCount < 8; z += 2)
            {
                if (!walkableCells[x, z] || (x * 3 + z * 5 + levelIndex) % 4 != 0)
                    continue;

                foreach (var direction in directions)
                {
                    var wallX = x + direction.x;
                    var wallZ = z + direction.y;
                    if (walkableCells[wallX, wallZ])
                        continue;

                    var torch = new GameObject("Blue Wall Flame").transform;
                    torch.SetParent(mazeRoot, false);
                    torch.position = GridToWorld(x, z) +
                                     new Vector3(direction.x, 0f, direction.y) * (CellSize * 0.43f) +
                                     Vector3.up * 1.8f;
                    torch.rotation = Quaternion.LookRotation(new Vector3(-direction.x, 0f, -direction.y));

                    var bracket = CreatePrimitive("Torch bracket", PrimitiveType.Cube, torch);
                    bracket.transform.localPosition = new Vector3(0f, -0.3f, -0.08f);
                    bracket.transform.localScale = new Vector3(0.13f, 0.42f, 0.16f);
                    bracket.GetComponent<Renderer>().sharedMaterial = trimMaterial;

                    var flame = CreatePrimitive("Blue flame", PrimitiveType.Sphere, torch);
                    flame.transform.localPosition = new Vector3(0f, 0.08f, 0.12f);
                    flame.transform.localScale = new Vector3(0.2f, 0.3f, 0.2f);
                    flame.GetComponent<Renderer>().sharedMaterial = torchMaterial;
                    flame.GetComponent<Collider>().enabled = false;

                    torchCount++;
                    break;
                }
            }
        }
    }

    private bool[,] GenerateMaze()
    {
        var open = new bool[gridSize, gridSize];
        var visited = new bool[cellCount, cellCount];
        var cells = new List<Vector2Int>();
        var stack = new Stack<Vector2Int>();
        var random = new System.Random(unchecked(Environment.TickCount ^ (levelIndex * 7919) ^ (++mazeGeneration * 104729)));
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
                if (next.x >= 0 && next.x < cellCount &&
                    next.y >= 0 && next.y < cellCount &&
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

        var itemCandidates = new List<Vector2Int>();
        foreach (var cell in cells)
        {
            itemCandidates.Add(new Vector2Int(1 + cell.x * 2, 1 + cell.y * 2));
        }

        for (var i = itemCandidates.Count - 1; i > 0; i--)
        {
            var swapIndex = random.Next(i + 1);
            var temporary = itemCandidates[i];
            itemCandidates[i] = itemCandidates[swapIndex];
            itemCandidates[swapIndex] = temporary;
        }

        var selectedCells = new List<Vector2Int>();
        var startGridCell = new Vector2Int(1, 1);
        var exitGridCell = new Vector2Int(gridSize - 2, gridSize - 2);
        foreach (var cell in itemCandidates)
        {
            if (GridDistance(cell, startGridCell) < 4 || GridDistance(cell, exitGridCell) < 4)
                continue;

            var separated = true;
            foreach (var selected in selectedCells)
            {
                if (GridDistance(cell, selected) < 4)
                {
                    separated = false;
                    break;
                }
            }

            if (!separated)
                continue;

            selectedCells.Add(cell);
            if (selectedCells.Count == KeyCount + RelicCount)
                break;
        }

        foreach (var cell in itemCandidates)
        {
            if (selectedCells.Count == KeyCount + RelicCount)
                break;
            if (!selectedCells.Contains(cell))
                selectedCells.Add(cell);
        }

        keyCells = selectedCells.GetRange(0, KeyCount).ToArray();
        relicCells = selectedCells.GetRange(KeyCount, RelicCount).ToArray();
        return open;
    }

    private void ConfigureLighting()
    {
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;
        RenderSettings.ambientIntensity = 0f;
        RenderSettings.reflectionIntensity = 0f;
        RenderSettings.fog = true;
        RenderSettings.fogColor = Color.black;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.022f;

        var directionalLight = GetComponent<Light>();
        if (directionalLight != null)
            directionalLight.enabled = false;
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
        playerCamera.clearFlags = CameraClearFlags.SolidColor;
        playerCamera.backgroundColor = Color.black;
        playerCamera.fieldOfView = 76f;
        playerCameraCullingMask = playerCamera.cullingMask;

        var flashlightObject = new GameObject("Flashlight");
        flashlightObject.transform.SetParent(cameraTransform, false);
        flashlightObject.transform.localPosition = Vector3.zero;
        flashlight = flashlightObject.AddComponent<Light>();
        flashlight.type = LightType.Spot;
        flashlight.color = new Color(0.72f, 0.82f, 1f);
        flashlight.intensity = 1500f;
        flashlight.range = 22f;
        flashlight.spotAngle = 72f;
        flashlight.shadows = LightShadows.Soft;
    }

    private void SetFlashlight(bool enabled)
    {
        flashlightOn = enabled;
        flashlight.enabled = enabled;
        if (playerCamera != null)
            playerCamera.cullingMask = enabled ? playerCameraCullingMask : 0;
    }

    private void CreateKeys()
    {
        for (var i = 0; i < keyCells.Length; i++)
        {
            var key = new GameObject("Ancient Key " + (i + 1)).transform;
            key.SetParent(mazeRoot, false);
            key.position = GridToWorld(keyCells[i].x, keyCells[i].y) + Vector3.up * 0.72f;
            AddKeyPart(key, PrimitiveType.Cylinder, new Vector3(0.2f, 0f, 0f),
                new Vector3(0.075f, 0.28f, 0.075f), new Vector3(0f, 0f, 90f));
            AddKeyPart(key, PrimitiveType.Sphere, new Vector3(-0.2f, 0f, 0f),
                new Vector3(0.32f, 0.32f, 0.1f), Vector3.zero);
            AddKeyPart(key, PrimitiveType.Cube, new Vector3(0.34f, -0.07f, 0f),
                new Vector3(0.09f, 0.17f, 0.08f), Vector3.zero);
            AddKeyPart(key, PrimitiveType.Cube, new Vector3(0.43f, 0.04f, 0f),
                new Vector3(0.09f, 0.13f, 0.08f), Vector3.zero);
            keys.Add(key);
        }
    }

    private void AddKeyPart(
        Transform parent,
        PrimitiveType shape,
        Vector3 localPosition,
        Vector3 scale,
        Vector3 localRotation)
    {
        var part = CreatePrimitive("Key detail", shape, parent);
        part.transform.localPosition = localPosition;
        part.transform.localRotation = Quaternion.Euler(localRotation);
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = keyMaterial;
        part.GetComponent<Collider>().enabled = false;
    }

    private void CreateRelics()
    {
        for (var i = 0; i < relicCells.Length; i++)
        {
            var relic = CreatePrimitive("Ancient Crystal " + (i + 1), PrimitiveType.Sphere, mazeRoot);
            relic.transform.position = GridToWorld(relicCells[i].x, relicCells[i].y) + Vector3.up * 0.85f;
            relic.transform.localScale = new Vector3(0.38f, 0.62f, 0.38f);
            relic.transform.rotation = Quaternion.Euler(0f, 0f, 45f);
            relic.GetComponent<Renderer>().sharedMaterial = relicMaterial;
            relic.GetComponent<Collider>().enabled = false;
            relics.Add(relic.transform);
        }
    }

    private void CreateExit()
    {
        var exitCell = gridSize - 2;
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

    private void CreateShadow()
    {
        var spawnCell = FindFarthestOpenCell(new Vector2Int(1, 1));
        var shadowObject = CreatePrimitive("Shadow Stalker", PrimitiveType.Capsule, mazeRoot);
        shadowObject.transform.position = GridToWorld(spawnCell.x, spawnCell.y) + Vector3.up * 0.95f;
        shadowObject.transform.localScale = new Vector3(0.76f, 1.35f, 0.66f);
        shadowObject.GetComponent<Renderer>().sharedMaterial = shadowMaterial;
        shadowObject.GetComponent<Collider>().enabled = false;
        shadow = shadowObject.transform;

        CreateShadowEye(new Vector3(-0.2f, 0.12f, 0.37f));
        CreateShadowEye(new Vector3(0.2f, 0.12f, 0.37f));
        shadowTarget = shadow.position;
    }

    private void CreateShadowEye(Vector3 localPosition)
    {
        var eye = CreatePrimitive("Shadow Eye", PrimitiveType.Sphere, shadow);
        eye.transform.localPosition = localPosition;
        eye.transform.localScale = new Vector3(0.17f, 0.12f, 0.1f);
        eye.GetComponent<Renderer>().sharedMaterial = shadowEyeMaterial;
        eye.GetComponent<Collider>().enabled = false;
    }

    private void CreateTraps()
    {
        var candidates = new List<Vector2Int>();
        var startCell = new Vector2Int(1, 1);
        var exitCell = new Vector2Int(gridSize - 2, gridSize - 2);
        var shadowCell = FindNearestOpenCell(shadow.position);
        var random = new System.Random(unchecked(8675309 + levelIndex * 7919 + mazeGeneration * 104729));

        for (var x = 1; x < gridSize - 1; x += 2)
        {
            for (var z = 1; z < gridSize - 1; z += 2)
            {
                var cell = new Vector2Int(x, z);
                if (!walkableCells[x, z] ||
                    GridDistance(cell, startCell) < 4 ||
                    GridDistance(cell, exitCell) < 4 ||
                    GridDistance(cell, shadowCell) < 4)
                    continue;

                var tooCloseToKey = false;
                foreach (var keyCell in keyCells)
                {
                    if (GridDistance(cell, keyCell) < 3)
                    {
                        tooCloseToKey = true;
                        break;
                    }
                }

                if (!tooCloseToKey)
                {
                    foreach (var relicCell in relicCells)
                    {
                        if (GridDistance(cell, relicCell) < 3)
                        {
                            tooCloseToKey = true;
                            break;
                        }
                    }
                }

                if (!tooCloseToKey)
                    candidates.Add(cell);
            }
        }

        for (var i = candidates.Count - 1; i > 0; i--)
        {
            var swapIndex = random.Next(i + 1);
            var temporary = candidates[i];
            candidates[i] = candidates[swapIndex];
            candidates[swapIndex] = temporary;
        }

        var placedCells = new List<Vector2Int>();
        foreach (var cell in candidates)
        {
            var separated = true;
            foreach (var placedCell in placedCells)
            {
                if (GridDistance(cell, placedCell) < 4)
                {
                    separated = false;
                    break;
                }
            }

            if (!separated)
                continue;

            CreateTrap(cell, random.Next(0, 40) / 10f);
            placedCells.Add(cell);
            if (placedCells.Count == trapCount)
                break;
        }
    }

    private void CreateTrap(Vector2Int cell, float phaseOffset)
    {
        var root = new GameObject("Spike Trap").transform;
        root.SetParent(mazeRoot, false);
        root.position = GridToWorld(cell.x, cell.y);

        var plate = CreatePrimitive("Trap plate", PrimitiveType.Cube, root);
        plate.transform.localPosition = new Vector3(0f, 0.04f, 0f);
        plate.transform.localScale = new Vector3(1.5f, 0.08f, 1.5f);
        plate.GetComponent<Renderer>().sharedMaterial = trapSafeMaterial;
        plate.GetComponent<Collider>().enabled = false;

        var spikes = new Transform[4];
        var renderers = new Renderer[4];
        var offsets = new[]
        {
            new Vector3(-0.4f, 0f, -0.4f),
            new Vector3(-0.4f, 0f, 0.4f),
            new Vector3(0.4f, 0f, -0.4f),
            new Vector3(0.4f, 0f, 0.4f)
        };

        for (var i = 0; i < spikes.Length; i++)
        {
            var spike = CreatePrimitive("Trap spike", PrimitiveType.Cylinder, root);
            spike.transform.localPosition = offsets[i] + Vector3.up * 0.12f;
            spike.transform.localScale = new Vector3(0.14f, 0.12f, 0.14f);
            renderers[i] = spike.GetComponent<Renderer>();
            renderers[i].sharedMaterial = trapSafeMaterial;
            spike.GetComponent<Collider>().enabled = false;
            spikes[i] = spike.transform;
        }

        traps.Add(new TrapHazard(root, plate.GetComponent<Renderer>(), spikes, renderers, phaseOffset));
    }

    private int GridDistance(Vector2Int first, Vector2Int second)
    {
        return Mathf.Abs(first.x - second.x) + Mathf.Abs(first.y - second.y);
    }

    private void UpdateTraps()
    {
        foreach (var trap in traps)
        {
            var phase = Mathf.Repeat(levelTime + trap.PhaseOffset, 4f);
            var warning = phase >= 2.6f && phase < 3.35f;
            var active = phase >= 3.35f;
            trap.PlateRenderer.sharedMaterial = active
                ? trapActiveMaterial
                : warning ? trapWarningMaterial : trapSafeMaterial;

            for (var i = 0; i < trap.Spikes.Length; i++)
            {
                var spike = trap.Spikes[i];
                var targetHeight = active ? 0.42f : warning ? 0.22f : 0.12f;
                var targetY = active ? 0.54f : warning ? 0.32f : 0.12f;
                var position = spike.localPosition;
                position.y = Mathf.MoveTowards(position.y, targetY, 2f * Time.deltaTime);
                spike.localPosition = position;
                var scale = spike.localScale;
                scale.y = Mathf.MoveTowards(scale.y, targetHeight, 1f * Time.deltaTime);
                spike.localScale = scale;
                trap.SpikeRenderers[i].sharedMaterial = active
                    ? trapActiveMaterial
                    : warning ? trapWarningMaterial : trapSafeMaterial;
            }

            if (active && Vector3.Distance(player.position, trap.Root.position) < 0.95f)
                DamagePlayer();
        }
    }

    private void DamagePlayer()
    {
        if (levelTime < nextDamageTime || gameState != GameState.Playing)
            return;

        playerHealth--;
        nextDamageTime = levelTime + 1.25f;
        damageFlashUntil = levelTime + 0.3f;
        if (playerHealth <= 0)
        {
            lossMessage = "Mbaroi shendeti. Shmangu kurthet dhe hijen.";
            gameState = GameState.GameOver;
            UnlockCursor();
            return;
        }

        ShowStatus("Kurthi te lendoi! Shmangu gjembat!");
    }

    private Vector2Int FindFarthestOpenCell(Vector2Int start)
    {
        var distances = new int[gridSize, gridSize];
        for (var x = 0; x < gridSize; x++)
        {
            for (var z = 0; z < gridSize; z++)
                distances[x, z] = -1;
        }

        var queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        distances[start.x, start.y] = 0;
        var farthest = start;

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (distances[current.x, current.y] > distances[farthest.x, farthest.y] &&
                IsSafeShadowSpawn(current))
                farthest = current;

            foreach (var direction in GridDirections)
            {
                var next = current + direction;
                if (next.x < 0 || next.x >= gridSize || next.y < 0 || next.y >= gridSize ||
                    !walkableCells[next.x, next.y] || distances[next.x, next.y] >= 0)
                    continue;

                distances[next.x, next.y] = distances[current.x, current.y] + 1;
                queue.Enqueue(next);
            }
        }

        return farthest;
    }

    private bool IsSafeShadowSpawn(Vector2Int cell)
    {
        var exitCell = new Vector2Int(gridSize - 2, gridSize - 2);
        if (GridDistance(cell, new Vector2Int(1, 1)) < 4 ||
            GridDistance(cell, exitCell) < 4)
            return false;

        foreach (var keyCell in keyCells)
        {
            if (GridDistance(cell, keyCell) < 3)
                return false;
        }

        foreach (var relicCell in relicCells)
        {
            if (GridDistance(cell, relicCell) < 3)
                return false;
        }

        return true;
    }

    private void UpdateShadow()
    {
        if (levelTime >= nextShadowPathTime &&
            (shadow.position - shadowTarget).sqrMagnitude < 0.04f)
        {
            var currentCell = FindNearestOpenCell(shadow.position);
            var playerCell = FindNearestOpenCell(player.position);
            var nextCell = FindNextPathCell(currentCell, playerCell);
            shadowTarget = nextCell == currentCell
                ? player.position + Vector3.up * 0.95f
                : GridToWorld(nextCell.x, nextCell.y) + Vector3.up * 0.95f;
            nextShadowPathTime = levelTime + 0.35f;
        }

        var target = shadowTarget;
        target.y = shadow.position.y;
        var toTarget = target - shadow.position;
        if (toTarget.sqrMagnitude > 0.01f)
        {
            shadow.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            shadow.position = Vector3.MoveTowards(shadow.position, target, shadowMoveSpeed * Time.deltaTime);
        }

        if (levelTime >= nextShadowMessageTime &&
            Vector3.Distance(player.position, shadow.position) < 11f)
        {
            ShowStatus("Degjohet nje hije qe po afrohet...");
            nextShadowMessageTime = levelTime + 6f;
        }

        if (Vector3.Distance(player.position, shadow.position) < 1.1f)
        {
            lossMessage = "Hija te kapi. Provo perseri dhe perdor sprintin.";
            gameState = GameState.GameOver;
            UnlockCursor();
        }
    }

    private Vector2Int FindNearestOpenCell(Vector3 position)
    {
        var nearest = new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt(position.x / CellSize), 0, gridSize - 1),
            Mathf.Clamp(Mathf.RoundToInt(position.z / CellSize), 0, gridSize - 1));
        if (walkableCells[nearest.x, nearest.y])
            return nearest;

        var best = new Vector2Int(1, 1);
        var bestDistance = float.MaxValue;
        for (var x = 0; x < gridSize; x++)
        {
            for (var z = 0; z < gridSize; z++)
            {
                if (!walkableCells[x, z])
                    continue;

                var dx = position.x - x * CellSize;
                var dz = position.z - z * CellSize;
                var distance = dx * dx + dz * dz;
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                best = new Vector2Int(x, z);
            }
        }

        return best;
    }

    private Vector2Int FindNextPathCell(Vector2Int start, Vector2Int target)
    {
        var visited = new bool[gridSize, gridSize];
        var previous = new Vector2Int[gridSize, gridSize];
        var queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        visited[start.x, start.y] = true;

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == target)
                break;

            foreach (var direction in GridDirections)
            {
                var next = current + direction;
                if (next.x < 0 || next.x >= gridSize || next.y < 0 || next.y >= gridSize ||
                    !walkableCells[next.x, next.y] || visited[next.x, next.y])
                    continue;

                visited[next.x, next.y] = true;
                previous[next.x, next.y] = current;
                queue.Enqueue(next);
            }
        }

        if (!visited[target.x, target.y] || start == target)
            return start;

        var pathCell = target;
        while (previous[pathCell.x, pathCell.y] != start)
            pathCell = previous[pathCell.x, pathCell.y];

        return pathCell;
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
        var moving = direction.sqrMagnitude > 0.01f;
        var wantsSprint = moving &&
                          (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed) &&
                          sprintStamina > 1f;
        if (wantsSprint)
            sprintStamina = Mathf.Max(0f, sprintStamina - 30f * Time.deltaTime);
        else
            sprintStamina = Mathf.Min(100f, sprintStamina + 19f * Time.deltaTime);
        var speed = wantsSprint ? 7.2f : 4.5f;

        if (characterController.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -1f;
        if (characterController.isGrounded && keyboard.spaceKey.wasPressedThisFrame)
            verticalVelocity = 6f;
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

            key.Rotate(Vector3.up, 100f * Time.deltaTime, Space.World);
            var keyPosition = key.position;
            keyPosition.y = 0.72f + Mathf.Sin(levelTime * 2.5f + i) * 0.12f;
            key.position = keyPosition;
            if (Vector3.Distance(player.position, key.position) > 1.35f)
                continue;

            Destroy(key.gameObject);
            keys.RemoveAt(i);
            collectedKeys++;
            ShowStatus("Celesi u mblodh!");
        }
    }

    private void CollectNearbyRelics()
    {
        for (var i = relics.Count - 1; i >= 0; i--)
        {
            var relic = relics[i];
            if (relic == null)
            {
                relics.RemoveAt(i);
                continue;
            }

            relic.Rotate(Vector3.up, 70f * Time.deltaTime, Space.World);
            var relicPosition = relic.position;
            relicPosition.y = 0.85f + Mathf.Sin(levelTime * 2f + i * 1.7f) * 0.12f;
            relic.position = relicPosition;
            if (Vector3.Distance(player.position, relic.position) > 1.4f)
                continue;

            Destroy(relic.gameObject);
            relics.RemoveAt(i);
            collectedRelics++;
            ShowStatus("Kristal i lashte u mblodh!");
        }
    }

    private void UpdateExit()
    {
        var unlocked = collectedKeys >= KeyCount;
        exitCollider.enabled = !unlocked;
        exitRenderer.sharedMaterial = unlocked ? exitOpenMaterial : exitLockedMaterial;

        var exitPosition = GridToWorld(gridSize - 2, gridSize - 2);
        if (Vector3.Distance(player.position, exitPosition) > 1.8f)
            return;

        if (unlocked)
        {
            gameState = levelIndex >= MaximumLevels ? GameState.GameComplete : GameState.LevelComplete;
            UnlockCursor();
        }
        else if (levelTime >= statusMessageUntil)
        {
            ShowStatus("Dalja eshte e mbyllur. Gjej te gjitha celesat!");
        }
    }

    private void ShowStatus(string message)
    {
        statusMessage = message;
        statusMessageUntil = levelTime + 2.5f;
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

    private sealed class TrapHazard
    {
        public readonly Transform Root;
        public readonly Renderer PlateRenderer;
        public readonly Transform[] Spikes;
        public readonly Renderer[] SpikeRenderers;
        public readonly float PhaseOffset;

        public TrapHazard(
            Transform root,
            Renderer plateRenderer,
            Transform[] spikes,
            Renderer[] spikeRenderers,
            float phaseOffset)
        {
            Root = root;
            PlateRenderer = plateRenderer;
            Spikes = spikes;
            SpikeRenderers = spikeRenderers;
            PhaseOffset = phaseOffset;
        }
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

    private Material CreateMaterial(string name, Color color)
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

        return material;
    }
}
