using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.NET.Common;
using BepInExResoniteShim;
using BepisResoniteWrapper;
using Elements.Core;
using FrooxEngine;
using FrooxEngine.ProtoFlux.Runtimes.Execution.Nodes;
using FrooxEngine.UIX;
using HarmonyLib;
using Renderite.Shared;

namespace SlotInspectorCounter;

[ResonitePlugin(PluginMetadata.GUID, PluginMetadata.NAME, PluginMetadata.VERSION, PluginMetadata.AUTHORS, PluginMetadata.REPOSITORY_URL)]
[BepInDependency(BepInExResoniteShim.PluginMetadata.GUID, BepInDependency.DependencyFlags.HardDependency)]
public class Plugin : BasePlugin
{
    internal static new ManualLogSource Log = null!;

    private static ConfigEntry<bool> Enabled;
    private static ConfigEntry<bool> RunInUpdates;
    private static ConfigEntry<int> RunInUpdatesAmount;

    private static ConfigEntry<bool> DynVars;
    private static ConfigEntry<bool> ReplaceVanillaButton;

    private static ConfigEntry<colorX> ClosedColor;
    private static ConfigEntry<colorX> OpenedColor;
    private static ConfigEntry<colorX> EmptyColor;

    private static ConfigEntry<bool> LerpColor;
    private static ConfigEntry<bool> LerpColorRootSlot;
    private static ConfigEntry<bool> LerpColorInspectRootSlot;
    private static ConfigEntry<int> LerpColorMax;

    private static ConfigEntry<colorX> LerpMinColor;
    private static ConfigEntry<colorX> LerpMidColor;
    private static ConfigEntry<colorX> LerpMaxColor;

    public override void Load()
    {
        Log = base.Log;

        Enabled = Config.Bind("General", "Enabled", true, "Should the mod be enabled");

        RunInUpdates = Config.Bind("General", "RunInUpdates", false, "RunInUpdates? Enable this if you're having issues with things applying.");
        RunInUpdatesAmount = Config.Bind("General", "RunInUpdates Amount", 1, "Amount of updates to wait.");

        DynVars = Config.Bind("General", "Dynvars", true, "Create DynVars for the Inspector Root Slot Count?");
        ReplaceVanillaButton = Config.Bind("General", "Replace Vanilla Button", true, "Should the mod replace the vanilla dropdown or create a new button");

        ClosedColor = Config.Bind("Base Colors", "Closed Color", new colorX(1f, 1f, 1f, 1f), "Collapsed Color");
        OpenedColor = Config.Bind("Base Colors", "Opened Color", new colorX(0.6f, 0.6f, 0.6f, 1f), "Expanded Color");
        EmptyColor = Config.Bind("Base Colors", "Empty Color", new colorX(1f, 1f, 1f, 1f), "Empty Color");
        
        LerpColor = Config.Bind("Lerp Settings", "Color Lerp", false, "Should the SlotCount color be lerped instead?");
        LerpColorRootSlot = Config.Bind("Lerp Settings", "Use Root Slot", false, "Use the RootSlot's Slot count as the max?");
        LerpColorInspectRootSlot = Config.Bind("Lerp Settings", "Use Inspected Slot", false, "Use the Inspected Slot's Slot count as the max?");
        LerpColorMax = Config.Bind("Lerp Settings", "Max Slot Count", 10000, "The amount of slots for the Color to be the Max Lerp Color");

        LerpMinColor = Config.Bind("Lerp Colors", "Min Lerp Color", new colorX(0f, 1f, 0f, 1f), "Min Lerp Color");
        LerpMidColor = Config.Bind("Lerp Colors", "Mid Lerp Color", new colorX(1f, 1f, 0f, 1f), "Mid Lerp Color");
        LerpMaxColor = Config.Bind("Lerp Colors", "Max Lerp Color", new colorX(1f, 0f, 0f, 1f), "Max Lerp Color");

        HarmonyInstance.PatchAll();

        Log.LogInfo($"Plugin {PluginMetadata.GUID} is loaded!");
    }

    [HarmonyPatch(typeof(SlotInspector), "OnChanges")]
    private class SlotInspector_Patch
    {
        public static void Postfix(SlotInspector __instance, SyncRef<Slot> ____rootSlot, SyncRef<TextExpandIndicator> ____expanderIndicator)
        {
            try
            {
                if (!Enabled.Value) return;

                SceneInspector inspector = __instance?.Slot?.GetComponentInParents<SceneInspector>();
                Slot insSlot = inspector?.Slot;
                if (insSlot == null) return;

                insSlot.ReferenceID.ExtractIDs(out ulong position, out byte allocationId);
                User user = insSlot.World.GetUserByAllocationID(allocationId);
                if (user == null || position < user.AllocationIDStart || !user.IsLocalUser && user != insSlot.World.LocalUser) return;

                if (RunInUpdates.Value)
                {
                    __instance.Slot.RunInUpdates(RunInUpdatesAmount.Value, () => ExpanderReplacer(__instance, inspector, ____rootSlot, ____expanderIndicator));
                }
                else
                {
                    ExpanderReplacer(__instance, inspector, ____rootSlot, ____expanderIndicator);
                }
            }
            catch (Exception e)
            {
                Log.LogError($"Error in SlotInspector Postfix: {e}");
            }
        }
    }

    private static void ExpanderReplacer(SlotInspector instance, SceneInspector inspector, SyncRef<Slot> _rootSlot, SyncRef<TextExpandIndicator> _expanderIndicator)
    {
        Slot rootSlot = _rootSlot.Target;
        if (rootSlot == null) return;

        int totalChildCount = CountSlots(rootSlot);

        string closedColor = $"<color={ClosedColor.Value.ToHexString()}>{totalChildCount}</color>";
        string openedColor = $"<color={OpenedColor.Value.ToHexString()}>{totalChildCount}</color>";
        string emptyColor = $"<color={EmptyColor.Value.ToHexString()}>{totalChildCount}</color>";

        Slot inspectorRoot = inspector.Root.Target;
        if (LerpColor.Value)
        {
            colorX baseColor = GetColorBasedOnSlotCount(totalChildCount, LerpColorInspectRootSlot.Value ? CountSlots(inspectorRoot) : LerpColorRootSlot.Value ? CountSlots(instance.World.RootSlot) : LerpColorMax.Value);

            closedColor = $"<color={baseColor.ToHexString()}>{totalChildCount}</color>";
            openedColor = $"<color={baseColor.MulValue(0.7f).ToHexString()}>{totalChildCount}</color>";
            emptyColor = $"<color={baseColor.MulValue(0.85f).ToHexString()}>{totalChildCount}</color>";
        }

        if (DynVars.Value)
        {
            DynamicVariableSpace dynVarSpace = inspector.Slot.GetComponentOrAttach<DynamicVariableSpace>();
            string dynVarSpaceName = dynVarSpace.SpaceName.Value;
            if (string.IsNullOrEmpty(dynVarSpaceName))
            {
                dynVarSpace.SpaceName.Value = "Inspector";
                dynVarSpace.Persistent = false;
            }

            if (inspectorRoot != null && rootSlot == inspectorRoot)
            {
                instance.Slot.RunInUpdates(2, () =>
                {
                    Slot slotvars = inspector.Slot.FindChildOrAdd("Slot Count Vars", false);

                    DynamicValueVariable<string> dynVarString = slotvars.GetComponentOrAttach<DynamicValueVariable<string>>();
                    string dynVarStringName = $"{dynVarSpaceName}/SlotCountString";
                    if (string.IsNullOrEmpty(dynVarString.VariableName.Value))
                    {
                        dynVarString.Persistent = false;
                        dynVarString.VariableName.Value = dynVarStringName;
                        dynVarString.Value.Value = openedColor;
                    }

                    DynamicValueVariable<int> dynVarInt = slotvars.GetComponentOrAttach<DynamicValueVariable<int>>();
                    string dynVarIntName = $"{dynVarSpaceName}/SlotCountInt";
                    if (string.IsNullOrEmpty(dynVarInt.VariableName.Value))
                    {
                        dynVarInt.Persistent = false;
                        dynVarInt.VariableName.Value = dynVarIntName;
                        dynVarInt.Value.Value = totalChildCount;
                    }

                    inspector.Slot.WriteDynamicVariable(dynVarStringName, openedColor);
                    inspector.Slot.WriteDynamicVariable(dynVarIntName, totalChildCount);
                });
            }
        }

        TextExpandIndicator expanderIndicator = _expanderIndicator.Target;
        if (expanderIndicator == null) return;

        if (!ReplaceVanillaButton.Value)
        {
            Slot newExpander = expanderIndicator.Slot.Parent.FindChild("RSIC - Button");
            if (newExpander == null)
            {
                newExpander = expanderIndicator.Slot.Duplicate();
                newExpander.Name = "RSIC - Button";
            }

            newExpander.OrderOffset = -1;

            TextExpandIndicator fallbackIndicator = expanderIndicator;
            expanderIndicator = newExpander.GetComponent<TextExpandIndicator>();
            if (expanderIndicator == null)
            {
                newExpander.Destroy();
                expanderIndicator = fallbackIndicator;
            }
        }

        expanderIndicator.Closed.Value = closedColor;
        expanderIndicator.Opened.Value = openedColor;

        ValueObjectInput<string> empty = expanderIndicator.Slot.GetComponent<ValueObjectInput<string>>();
        if (empty != null || expanderIndicator.Empty.IsLinked)
        {
            empty.Value.Value = emptyColor;
        }
        else
        {
            expanderIndicator.Empty.Value = emptyColor;
        }
    }

    private static int CountSlots(Slot slot)
    {
        if (slot == null) return 0;

        int slotCount = 0;

        try
        {
            slot.ForeachChild(_ => slotCount++);
        }
        catch (InvalidOperationException e) when (e.Message.Contains("Collection was modified"))
        {
            // ignore this specific InvalidOperationException
        }

        return slotCount;
    }

    private static colorX Lerp(colorX a, colorX b, float t, ColorProfile colorProfile)
    {
        // t = t * t * (3 - 2 * t);
        return new colorX(
            a.r + (b.r - a.r) * t,
            a.g + (b.g - a.g) * t,
            a.b + (b.b - a.b) * t,
            a.a + (b.a - a.a) * t,
            colorProfile
        );
    }

    private static colorX GetColorBasedOnSlotCount(int slotCount, int maxSlotCount)
    {
        colorX green = LerpMinColor.Value;
        colorX yellow = LerpMidColor.Value;
        colorX red = LerpMaxColor.Value;
        ColorProfile profile = GetMostCommonProfile(green.Profile, yellow.Profile, red.Profile);

        float t = (float)slotCount / maxSlotCount;

        return t <= 0.5f
                ? Lerp(green, yellow, t * 2, profile)
                : Lerp(yellow, red, (t - 0.5f) * 2, profile);
    }

    private static ColorProfile GetMostCommonProfile(ColorProfile a, ColorProfile b, ColorProfile c)
    {
        ColorProfile[] profiles = { a, b, c };

        return profiles.GroupBy(p => p)
                       .OrderByDescending(g => g.Count())
                       .First()
                       .Key;
    }
}