using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.XR;

namespace DomainExpansion
{
    [BepInPlugin("batcat.domainexpansion", "Domain Expansion", "1.1.5")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;

        private ConfigEntry<float> chargeSeconds;
        private ConfigEntry<float> domainDuration;
        private ConfigEntry<float> fingertipOffset;
        private ConfigEntry<string> activationButton;
        private ConfigEntry<float> fallbackX;
        private ConfigEntry<float> fallbackY;
        private ConfigEntry<float> fallbackZ;
        private Transform indexBone;
        private bool loggedBone;

        private Transform rightHand;
        private Transform playerRoot;
        private GameObject chargeOrb;
        private Material chargeMaterial;
        private DomainEffect effect;

        private bool comboWasHeld;
        private bool charging;
        private float chargeTimer;
        private float effectTimer;
        private float refTimer;
        private float handSearchTimer;
        private int errorCount;
        private bool loggedDevice;
        private bool loggedCombo;

        private void Awake()
        {
            Log = Logger;
            chargeSeconds = Config.Bind("Activation",
                "ChargeSeconds", 2.0f,
                "How long B + Grip must be held before releasing to activate the domain. Decimals are supported (for example 1.5).");
            domainDuration = Config.Bind("Effect",
                "DomainDurationSeconds", 8.0f,
                "How long the domain stays expanded after activation.");
            fingertipOffset = Config.Bind("Activation",
                "FingertipForwardOffset", 0.025f,
                "Small forward offset from the detected right index fingertip, in meters.");
            activationButton = Config.Bind("Activation",
                "Button", "B",
                "Button held together with Grip. Options: B, A, Trigger, StickClick. Try another if B is not detected on your headset.");
            fallbackX = Config.Bind("Activation", "FallbackOffsetX", 0f,
                "Only used if the finger bone is not found. Orb offset from the hand, in hand-local meters (X = sideways).");
            fallbackY = Config.Bind("Activation", "FallbackOffsetY", 0f,
                "Only used if the finger bone is not found. Orb offset from the hand, in hand-local meters (Y = up).");
            fallbackZ = Config.Bind("Activation", "FallbackOffsetZ", 0.09f,
                "Only used if the finger bone is not found. Orb offset from the hand, in hand-local meters (Z = forward).");
            chargeSeconds.Value = Mathf.Max(0.1f, chargeSeconds.Value);
            domainDuration.Value = Mathf.Max(1f, domainDuration.Value);
            fingertipOffset.Value = Mathf.Clamp(fingertipOffset.Value, -0.1f, 0.15f);
            Logger.LogInfo("Domain Expansion loaded. Hold RIGHT B + Grip, then release after charging.");
        }

        private void Update()
        {
            try { Tick(); }
            catch (Exception e)
            {
                if (errorCount++ < 5) Log.LogError("Domain Expansion error: " + e);
            }
        }

        private void Tick()
        {
            refTimer -= Time.deltaTime;
            if (refTimer <= 0f)
            {
                refTimer = 0.5f;
                UpdatePlayerReferences();
            }

            bool held = IsBAndGripHeld();

            if (held && !comboWasHeld)
            {
                if (!loggedCombo) { loggedCombo = true; Log.LogInfo("B + Grip detected - charging started."); }
                charging = true;
                chargeTimer = 0f;
                CreateChargeOrb();
            }

            if (held && charging)
            {
                chargeTimer += Time.deltaTime;
            }

            if (!held && comboWasHeld && charging)
            {
                if (chargeTimer >= Mathf.Max(0.1f, chargeSeconds.Value))
                {
                    Camera cam = Camera.main;
                    Vector3 origin;
                    if (cam != null) origin = cam.transform.position;
                    else if (playerRoot != null) origin = playerRoot.position + Vector3.up * 1.2f;
                    else if (rightHand != null) origin = rightHand.position;
                    else origin = Vector3.zero;
                    StartDomain(origin);
                }
                charging = false;
                DestroyChargeOrb();
            }

            if (effect != null)
            {
                effectTimer += Time.deltaTime;
                effect.UpdateEffect(Time.deltaTime, effectTimer, domainDuration.Value);
                if (effectTimer >= domainDuration.Value)
                {
                    effect.Dispose();
                    effect = null;
                }
            }

            comboWasHeld = held;
        }

        private Type pollerType;
        private bool pollerFieldsLogged;
        private readonly System.Collections.Generic.Dictionary<string, string> lastInput =
            new System.Collections.Generic.Dictionary<string, string>();

        private object GetPoller()
        {
            try
            {
                if (pollerType == null) pollerType = Type.GetType("ControllerInputPoller, Assembly-CSharp");
                if (pollerType == null) return null;
                object inst = pollerType.GetField("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                    ?? pollerType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null)
                    ?? pollerType.GetField("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                    ?? pollerType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                if (inst != null && !pollerFieldsLogged)
                {
                    pollerFieldsLogged = true;
                    string names = "";
                    foreach (FieldInfo f in pollerType.GetFields(BindingFlags.Public | BindingFlags.Instance))
                        if (f.Name.ToLowerInvariant().Contains("right")) names += f.Name + " ";
                    Log.LogInfo("ControllerInputPoller right-hand fields: " + names);
                }
                return inst;
            }
            catch { return null; }
        }

        private bool PollerBool(object inst, string field)
        {
            if (inst == null) return false;
            try
            {
                object v = pollerType.GetField(field, BindingFlags.Public | BindingFlags.Instance)?.GetValue(inst);
                return v is bool && (bool)v;
            }
            catch { return false; }
        }

        private float PollerFloat(object inst, string field)
        {
            if (inst == null) return 0f;
            try
            {
                object v = pollerType.GetField(field, BindingFlags.Public | BindingFlags.Instance)?.GetValue(inst);
                return v is float ? (float)v : 0f;
            }
            catch { return 0f; }
        }

        private void LogInput(string key, string value)
        {
            string old;
            if (lastInput.TryGetValue(key, out old) && old == value) return;
            lastInput[key] = value;
            Log.LogInfo("Input " + key + " = " + value);
        }

        private void LateUpdate()
        {
            try { if (charging) UpdateChargeOrb(); }
            catch (Exception e)
            {
                if (errorCount++ < 5) Log.LogError("Domain Expansion orb error: " + e);
            }
        }

        private bool IsBAndGripHeld()
        {
            InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (!right.isValid)
            {
                if (loggedDevice) { loggedDevice = false; Log.LogWarning("Right controller lost."); }
                return false;
            }
            if (!loggedDevice)
            {
                loggedDevice = true;
                Log.LogInfo("Right controller found: " + right.name);
            }

            object poller = GetPoller();

            bool xrPrimary = false, xrSecondary = false, xrGripBtn = false, xrTrigBtn = false, xrStick = false;
            float xrGripAxis = 0f, xrTrigAxis = 0f;
            right.TryGetFeatureValue(CommonUsages.primaryButton, out xrPrimary);
            right.TryGetFeatureValue(CommonUsages.secondaryButton, out xrSecondary);
            right.TryGetFeatureValue(CommonUsages.gripButton, out xrGripBtn);
            right.TryGetFeatureValue(CommonUsages.triggerButton, out xrTrigBtn);
            right.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out xrStick);
            right.TryGetFeatureValue(CommonUsages.grip, out xrGripAxis);
            right.TryGetFeatureValue(CommonUsages.trigger, out xrTrigAxis);

            bool pollB = PollerBool(poller, "rightControllerSecondaryButton");
            bool pollA = PollerBool(poller, "rightControllerPrimaryButton");
            bool pollGrab = PollerBool(poller, "rightGrab");
            float pollGrip = PollerFloat(poller, "rightControllerGripFloat");
            float pollTrig = PollerFloat(poller, "rightControllerIndexFloat");

            // Log every change so we can see exactly what this headset sends.
            LogInput("XR secondaryButton", xrSecondary.ToString());
            LogInput("XR primaryButton", xrPrimary.ToString());
            LogInput("XR gripButton", xrGripBtn.ToString());
            LogInput("XR grip>0.5", (xrGripAxis > 0.5f).ToString());
            LogInput("XR trigger>0.5", (xrTrigAxis > 0.5f).ToString());
            LogInput("XR stickClick", xrStick.ToString());
            LogInput("Game B (rightControllerSecondaryButton)", pollB.ToString());
            LogInput("Game A (rightControllerPrimaryButton)", pollA.ToString());
            LogInput("Game rightGrab", pollGrab.ToString());
            LogInput("Game grip>0.5", (pollGrip > 0.5f).ToString());

            bool gripPressed = xrGripBtn || xrGripAxis >= 0.65f || pollGrab || pollGrip >= 0.65f;

            bool buttonPressed;
            string mode = (activationButton.Value ?? "B").Trim().ToLowerInvariant();
            if (mode == "a") buttonPressed = xrPrimary || pollA;
            else if (mode == "trigger") buttonPressed = xrTrigBtn || xrTrigAxis >= 0.65f || pollTrig >= 0.65f;
            else if (mode == "stickclick" || mode == "stick") buttonPressed = xrStick;
            else buttonPressed = xrSecondary || pollB;

            return buttonPressed && gripPressed;
        }

        private void UpdatePlayerReferences()
        {
            try
            {
                if (rightHand == null)
                {
                    handSearchTimer -= 0.5f;
                    if (handSearchTimer <= 0f)
                    {
                        handSearchTimer = 3f;
                        foreach (Transform t in UnityEngine.Object.FindObjectsOfType<Transform>())
                        {
                            string n = t.name.ToLowerInvariant();
                            if (n == "righthandtransform" || n == "right hand controller" || n == "righthandanchor")
                            {
                                rightHand = t;
                                Log.LogInfo("Fallback right hand found: " + t.name);
                                break;
                            }
                        }
                    }
                }

                Type taggerType = Type.GetType("GorillaTagger, Assembly-CSharp");
                if (taggerType == null) return;

                object instance = taggerType.GetProperty("Instance",
                    BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null)
                    ?? taggerType.GetField("Instance",
                    BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                if (instance == null) return;

                object handObject = taggerType.GetField("rightHandTransform",
                    BindingFlags.Public | BindingFlags.Instance)?.GetValue(instance);
                Transform foundHand = (handObject as Transform) ?? (handObject as Component)?.transform;
                if (foundHand != null) rightHand = foundHand;

                object rig = taggerType.GetField("offlineVRRig",
                    BindingFlags.Public | BindingFlags.Instance)?.GetValue(instance);
                Transform rigTransform = (rig as Component)?.transform;
                if (rigTransform != null) playerRoot = rigTransform;
                else if (rightHand != null) playerRoot = rightHand.root;
            }
            catch { }
        }

        private static string PathOf(Transform t, Transform stopAt)
        {
            string p = "";
            for (Transform c = t; c != null && c != stopAt; c = c.parent)
                p = c.name.ToLowerInvariant() + "/" + p;
            return p;
        }

        private static bool SegmentMatches(string path, bool right)
        {
            string word = right ? "right" : "left";
            string suffix1 = right ? ".r" : ".l";
            string suffix2 = right ? "_r" : "_l";
            foreach (string seg in path.Split('/'))
            {
                if (seg.Length == 0) continue;
                if (seg.Contains(word) || seg.EndsWith(suffix1) || seg.EndsWith(suffix2)) return true;
            }
            return false;
        }

        // Finds the tip-most bone of the right index finger on the player's own avatar.
        private Transform FindIndexBone()
        {
            if (playerRoot == null) return null;
            Transform best = null;
            int bestDepth = -1;
            List<string> seen = new List<string>();
            foreach (Transform t in playerRoot.GetComponentsInChildren<Transform>(true))
            {
                string path = PathOf(t, playerRoot);
                if (!t.name.ToLowerInvariant().Contains("index")) continue;
                seen.Add(path);
                if (!SegmentMatches(path, true) || SegmentMatches(path, false)) continue;
                int depth = 0;
                for (Transform p = t; p != null; p = p.parent) depth++;
                if (depth > bestDepth) { best = t; bestDepth = depth; }
            }
            if (!loggedBone)
            {
                loggedBone = true;
                Log.LogInfo(best != null
                    ? "Index fingertip bone: " + PathOf(best, playerRoot)
                    : "No right index finger bone found. Index-like transforms seen: " + string.Join(" | ", seen.ToArray()));
            }
            return best;
        }

        private void CreateChargeOrb()
        {
            DestroyChargeOrb();
            chargeOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            chargeOrb.name = "DomainExpansion_ChargingOrb";
            chargeOrb.transform.localScale = Vector3.one * 0.075f;
            Collider c = chargeOrb.GetComponent<Collider>();
            if (c != null) Destroy(c);

            indexBone = FindIndexBone();
            chargeMaterial = Visuals.MakeMaterial(new Color(0.82f, 0.88f, 1f, 1f));
            Visuals.Apply(chargeOrb, chargeMaterial);
            if (chargeMaterial == null) Log.LogWarning("No usable shader found for the charge orb - using default material.");
        }

        private void UpdateChargeOrb()
        {
            if (chargeOrb == null) return;

            Vector3 pos;
            if (indexBone != null)
            {
                Vector3 dir = indexBone.parent != null
                    ? indexBone.position - indexBone.parent.position
                    : indexBone.forward;
                dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : indexBone.forward;
                pos = indexBone.position + dir * fingertipOffset.Value;
            }
            else if (rightHand != null)
            {
                pos = rightHand.TransformPoint(new Vector3(fallbackX.Value, fallbackY.Value, fallbackZ.Value));
            }
            else return;
            chargeOrb.transform.position = pos;

            float required = Mathf.Max(0.1f, chargeSeconds.Value);
            float progress = Mathf.Clamp01(chargeTimer / required);
            float pulse = 1f + Mathf.Sin(Time.time * 10f) * 0.10f;
            float diameter = Mathf.Lerp(0.03f, 0.075f, progress) * pulse;
            chargeOrb.transform.localScale = Vector3.one * diameter;

            if (chargeMaterial != null)
            {
                // Charge shifts from a blue glow to a bright white core.
                Visuals.SetColor(chargeMaterial, Color.Lerp(
                    new Color(0.25f, 0.45f, 1f, 1f),
                    new Color(0.96f, 0.98f, 1f, 1f), progress));
            }
        }

        private void DestroyChargeOrb()
        {
            if (chargeOrb != null) Destroy(chargeOrb);
            chargeOrb = null;
            if (chargeMaterial != null) Destroy(chargeMaterial);
            chargeMaterial = null;
        }

        private void StartDomain(Vector3 position)
        {
            if (effect != null) effect.Dispose();
            Log.LogInfo("Domain activated at " + position);
            effect = new DomainEffect();
            effect.Create(position);
            effectTimer = 0f;
        }

        private void OnDestroy()
        {
            DestroyChargeOrb();
            if (effect != null) effect.Dispose();
        }
    }

    internal class DomainEffect
    {
        private class Streak
        {
            public Transform t;
            public Vector3 vel;
        }

        private const float Radius = 45f;

        private GameObject root;
        private GameObject shell;
        private GameObject galaxyA;
        private GameObject galaxyB;
        private Material shellMat;
        private Material starMat;
        private Material[] palette;
        private readonly List<Streak> streaks = new List<Streak>();
        private float expansion;

        private static readonly Color[] PaletteColors =
        {
            new Color(0.35f, 0.85f, 1.00f, 1f),
            new Color(0.25f, 0.45f, 1.00f, 1f),
            new Color(0.62f, 0.36f, 1.00f, 1f),
            new Color(1.00f, 0.42f, 0.92f, 1f),
            new Color(1.00f, 1.00f, 1.00f, 1f)
        };

        public void Create(Vector3 position)
        {
            root = new GameObject("InfiniteVoid_LocalVisual");
            root.transform.position = position;

            shellMat = Visuals.MakeMaterial(Color.white);
            starMat = Visuals.MakeMaterial(Color.white);
            palette = new Material[PaletteColors.Length];
            for (int i = 0; i < palette.Length; i++) palette[i] = Visuals.MakeMaterial(PaletteColors[i]);

            // Opaque sky: starts as a white flash, then falls to deep black-blue.
            shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shell.name = "InfiniteVoid_Sky";
            shell.transform.SetParent(root.transform, false);
            shell.transform.localScale = Vector3.zero;
            Collider collider = shell.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);
            Visuals.Apply(shell, shellMat);

            BuildStars(700, 10f, 42f);
            galaxyA = BuildGalaxy(new Vector3(24f, 9f, -22f), new Vector3(35f, 0f, 20f), 11f, 650,
                new Color(1f, 0.92f, 0.8f), new Color(0.35f, 0.55f, 1f));
            galaxyB = BuildGalaxy(new Vector3(-26f, -6f, 20f), new Vector3(-50f, 30f, -15f), 9f, 550,
                new Color(1f, 0.85f, 0.95f), new Color(0.7f, 0.4f, 1f));

            MakeRing(0f, 22f, 0.09f, palette[0]).transform.localRotation = Quaternion.Euler(24f, 0f, 12f);
            MakeRing(0f, 29f, 0.07f, palette[3]).transform.localRotation = Quaternion.Euler(-38f, 0f, -20f);

            // Rushing streams of light: the "information overload".
            for (int i = 0; i < 140; i++) SpawnStreak();
        }

        private ParticleSystem SetupSystem(GameObject go, int count)
        {
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = count + 16;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startSpeed = 0f;
            main.startLifetime = 1000000f;
            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = false;
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.enabled = false;
            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = starMat;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private static void FillParticle(ref ParticleSystem.Particle p, Vector3 pos, Color c, float size)
        {
            p.position = pos;
            p.velocity = Vector3.zero;
            p.startColor = (Color32)c;
            p.startSize = size;
            p.startLifetime = 1000000f;
            p.remainingLifetime = 1000000f;
        }

        private void BuildStars(int count, float rMin, float rMax)
        {
            if (starMat == null) return;
            GameObject go = new GameObject("InfiniteVoid_Stars");
            go.transform.SetParent(root.transform, false);
            ParticleSystem ps = SetupSystem(go, count);
            ParticleSystem.Particle[] arr = new ParticleSystem.Particle[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 p = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(rMin, rMax);
                float pick = UnityEngine.Random.value;
                Color c = pick < 0.6f ? new Color(0.9f, 0.93f, 1f)
                        : pick < 0.8f ? new Color(0.6f, 0.8f, 1f)
                        : pick < 0.9f ? new Color(0.8f, 0.65f, 1f)
                        : new Color(1f, 0.75f, 0.95f);
                FillParticle(ref arr[i], p, c, UnityEngine.Random.Range(0.05f, 0.2f) * (p.magnitude / 20f));
            }
            ps.Play();
            ps.SetParticles(arr, count);
        }

        private GameObject BuildGalaxy(Vector3 pos, Vector3 euler, float radius, int count, Color inner, Color outer)
        {
            GameObject go = new GameObject("InfiniteVoid_Galaxy");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            if (starMat == null) return go;

            ParticleSystem ps = SetupSystem(go, count);
            ParticleSystem.Particle[] arr = new ParticleSystem.Particle[count];
            for (int i = 0; i < count; i++)
            {
                float t = Mathf.Pow(UnityEngine.Random.value, 1.6f);
                float r = t * radius + UnityEngine.Random.Range(-0.6f, 0.6f);
                float angle = t * 7.5f + (i % 2) * Mathf.PI + UnityEngine.Random.Range(-0.25f, 0.25f);
                float y = UnityEngine.Random.Range(-0.5f, 0.5f) * (1f - t * 0.6f);
                Vector3 p = new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
                float size = UnityEngine.Random.Range(0.12f, 0.4f) * (1.4f - t * 0.6f);
                FillParticle(ref arr[i], p, Color.Lerp(inner, outer, t), size);
            }
            ps.Play();
            ps.SetParticles(arr, count);
            return go;
        }

        private void SpawnStreak()
        {
            Streak st = new Streak();
            GameObject go = new GameObject("InfiniteVoid_InfoStreak");
            go.transform.SetParent(root.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            float len = UnityEngine.Random.Range(2.5f, 9f);
            line.SetPosition(0, Vector3.zero);
            line.SetPosition(1, new Vector3(0f, 0f, -len));
            line.startWidth = UnityEngine.Random.Range(0.04f, 0.14f);
            line.endWidth = 0f;
            Material m = palette[UnityEngine.Random.Range(0, palette.Length)];
            if (m != null) line.sharedMaterial = m;
            st.t = go.transform;
            PlaceStreak(st, true);
            streaks.Add(st);
        }

        private void PlaceStreak(Streak st, bool initial)
        {
            Vector3 p = initial
                ? UnityEngine.Random.insideUnitSphere * (Radius * 0.9f)
                : UnityEngine.Random.onUnitSphere * (Radius * 0.9f);
            Vector3 dir = -p.normalized + UnityEngine.Random.onUnitSphere * 0.7f;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();
            st.vel = dir * UnityEngine.Random.Range(7f, 20f);
            st.t.localPosition = p;
            st.t.localRotation = Quaternion.LookRotation(dir);
        }

        private GameObject MakeRing(float y, float radius, float width, Material material)
        {
            GameObject go = new GameObject("InfiniteVoid_OrbitRing");
            go.transform.SetParent(root.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 128;
            line.startWidth = width;
            line.endWidth = width;
            if (material != null) line.sharedMaterial = material;
            for (int i = 0; i < 128; i++)
            {
                float a = i * Mathf.PI * 2f / 128f;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius));
            }
            return go;
        }

        public void UpdateEffect(float dt, float elapsed, float duration)
        {
            if (root == null) return;

            float fadeIn = Mathf.Clamp01(elapsed / 1.2f);
            float fadeOut = Mathf.Clamp01((duration - elapsed) / 1.0f);
            expansion = Mathf.Min(1f, expansion + dt * 0.85f);
            float scale = Mathf.Min(fadeIn, fadeOut) * expansion;
            root.transform.localScale = Vector3.one * scale;
            root.transform.Rotate(Vector3.up, dt * 1.0f, Space.Self);

            if (shell != null)
            {
                float s = Radius * 2f;
                // Negative X flips the winding so the sky renders from the inside.
                shell.transform.localScale = new Vector3(-s, s, s);
                float flash = Mathf.Clamp01(elapsed / 1.4f);
                Visuals.SetColor(shellMat, Color.Lerp(Color.white, new Color(0.01f, 0.01f, 0.03f, 1f), flash));
            }

            if (galaxyA != null) galaxyA.transform.Rotate(Vector3.up, dt * 5f, Space.Self);
            if (galaxyB != null) galaxyB.transform.Rotate(Vector3.up, -dt * 4f, Space.Self);

            float limit = Radius * Radius;
            for (int i = 0; i < streaks.Count; i++)
            {
                Streak st = streaks[i];
                if (st.t == null) continue;
                Vector3 lp = st.t.localPosition + st.vel * dt;
                if (lp.sqrMagnitude > limit) PlaceStreak(st, false);
                else st.t.localPosition = lp;
            }
        }

        public void Dispose()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            if (shellMat != null) UnityEngine.Object.Destroy(shellMat);
            if (starMat != null) UnityEngine.Object.Destroy(starMat);
            if (palette != null)
                foreach (Material m in palette)
                    if (m != null) UnityEngine.Object.Destroy(m);
            streaks.Clear();
        }
    }

    internal static class Visuals
    {
        private static Shader cached;
        private static bool searched;

        private static readonly string[] Candidates =
        {
            "Sprites/Default",
            "Universal Render Pipeline/Unlit",
            "GUI/Text Shader",
            "Unlit/Color",
            "UI/Default",
            "GorillaTag/UberShader",
            "Legacy Shaders/Particles/Alpha Blended",
            "Standard"
        };

        // Shader.Find only works for shaders that were built into the game, so
        // try several, then fall back to borrowing one the game has loaded.
        public static Shader GetShader()
        {
            if (cached != null || searched) return cached;
            searched = true;

            foreach (string name in Candidates)
            {
                Shader s = Shader.Find(name);
                if (s != null && s.isSupported)
                {
                    cached = s;
                    Plugin.Log.LogInfo("Using shader: " + name);
                    return cached;
                }
            }

            Shader[] all = Resources.FindObjectsOfTypeAll<Shader>();
            string[] prefer = { "unlit", "sprite", "default", "particle", "text" };
            foreach (string key in prefer)
            {
                foreach (Shader s in all)
                {
                    if (s == null || !s.isSupported) continue;
                    string n = s.name.ToLowerInvariant();
                    if (n.StartsWith("hidden")) continue;
                    if (n.Contains(key))
                    {
                        cached = s;
                        Plugin.Log.LogInfo("Using borrowed shader: " + s.name);
                        return cached;
                    }
                }
            }

            Plugin.Log.LogError("No usable shader found in this game build.");
            return null;
        }

        public static Material MakeMaterial(Color color)
        {
            Shader s = GetShader();
            if (s == null) return null;
            Material m = new Material(s);
            SetColor(m, color);
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            bool set = false;
            if (m.HasProperty("_BaseColor")) { m.SetColor("_BaseColor", c); set = true; }
            if (m.HasProperty("_Color")) { m.SetColor("_Color", c); set = true; }
            if (m.HasProperty("_TintColor")) { m.SetColor("_TintColor", c); set = true; }
            if (!set) m.color = c;
        }

        public static void Apply(GameObject go, Material m)
        {
            if (m == null) return;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = m;
        }
    }
}
