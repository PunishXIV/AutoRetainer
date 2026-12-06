using AutoRetainer.Internal;
using AutoRetainer.Modules.Voyage;
using AutoRetainer.Scheduler.Handlers;
using AutoRetainer.Scheduler.Tasks;
using AutoRetainer.UI.NeoUI.Experiments;
using AutoRetainerAPI.Configuration;
using CsvHelper;
using CsvHelper.Configuration;
using Dalamud.Bindings.ImPlot;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Memory;
using Dalamud.Utility;
using ECommons.Automation;
using ECommons.Events;
using ECommons.ExcelServices;
using ECommons.ExcelServices.TerritoryEnumeration;
using ECommons.GameHelpers;
using ECommons.IPC;
using ECommons.MathHelpers;
using ECommons.Reflection;
using ECommons.Throttlers;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using System;
using System.Globalization;

using System.IO;
using System.Reflection;

//using OtterGui.Text.EndObjects;
using System.Text.RegularExpressions;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using CharaData = (string Name, ushort World);
using GrandCompany = ECommons.ExcelServices.GrandCompany;

namespace AutoRetainer.Helpers;

public static unsafe class Utils
{
    public static List<uint> ItemsBannedFromSelling => field ??= [10155, 10373, 22317, .. Item.Values.Where(x => x.MateriaSlotCount == 3 && x.GetRarity() == ItemRarity.Blue).Select(x => x.RowId)];
    public static List<uint> ItemsBannedFromDiscarding => field ??= [.. ItemsBannedFromSelling, .. GenericHelpers.Range(22500u, 22507u)];

    public static uint FindMinimumItemCondition(uint itemId, bool searchArmory)
    {
        var minConddition = 60000u;
        foreach(var x in searchArmory ? Utils.PlayerInventoryWithArmory : Utils.PlayerInvetories)
        {
            var cont = InventoryManager.Instance()->GetInventoryContainer(x);
            for(var i = 0; i < cont->Size; i++)
            {
                var item = cont->GetInventorySlot(i);
                if(item->ItemId == itemId)
                {
                    if(item->Condition < minConddition)
                    {
                        minConddition = item->Condition;
                    }
                }
            }
        }
        return minConddition;
    }

    public static bool ShouldExcludeItemByMirageOrCabinet(uint itemId, uint? condition)
    {
        return S.CabinetManager.ShouldExcludeItemFromProcessing(itemId, condition) || S.MirageManager.ShouldExcludeItemFromProcessing(itemId, condition);
    }

    public static void EvaluateGrandfathering()
    {
        if(C.ShouldGrandfatherSubmarineCharacterCount == null)
        {
            var charactersEnabledToGrandfather = 10;
            var cnt = C.OfflineData.Where(x => x.WorkshopEnabled && x.EnabledSubs.Count > 0);
            C.ShouldGrandfatherSubmarineCharacterCount = cnt.Count() > charactersEnabledToGrandfather;
            PluginLog.Information($"Submersible-enabled characters count: {cnt.Count()}, grandfathering result: {C.ShouldGrandfatherSubmarineCharacterCount}");
        }
        if(C.ShouldGrandfatherRetainerCount == null)
        {
            var retainersEnabledToGrandfather = 4;
            var cnt = C.OfflineData.Where(x => x.Enabled && x.GetEnabledRetainers().Length > retainersEnabledToGrandfather);
            C.ShouldGrandfatherRetainerCount = cnt.Any();
            PluginLog.Information($"Submersible-enabled characters count: {cnt.Count()}, grandfathering result: {C.ShouldGrandfatherSubmarineCharacterCount}");
        }
    }

    public static string FormatGil(long input)
    {
        if(input < 1000)
        {
            return $"{input:N0}";
        }

        if(input < 10000)
        {
            return $"{input / 1000d:N2}K";
        }

        if(input < 100000)
        {
            return $"{input / 1000d:N1}K";
        }

        if(input < 1000000)
        {
            return $"{input / 1000d:N0}K";
        }

        if(input < 10000000)
        {
            return $"{input / 1000000d:N2}M";
        }

        if(input < 100000000)
        {
            return $"{input / 1000000d:N1}M";
        }

        return $"{input / 1000000d:N0}M";
    }

    public static void ConfirmYesno(IEnumerable<string> options)
    {
        var addon = GetSpecificYesno([.. options]);
        if(addon != null)
        {
            var m = new AddonMaster.SelectYesno(addon);
            if(EzThrottler.Throttle("ConfirmYesno" + m.Text))
            {
                m.Yes();
            }
        }
    }

    public static bool ShouldHETBySettings(this OfflineCharacterData data)
    {
        return !C.NoHetWhenNothingEnabled || data.Enabled || data.WorkshopEnabled;
    }

    public static bool IsNightModeActive()
    {
        return C.NightMode || (C.NightModeAutoWsLocked && S.WorkstationMonitor.Locked);
    }

    public static bool IsItemAlreadyMiraged(uint itemId)
    {
        return GlamourLog.IsItemOwned(itemId);
    }

    public static bool CanItemBePartOfMirageSet(uint itemId)
    {
        return Ref<bool>.Get($"{itemId}_mirageset", () =>
        {
            foreach(var x in MirageStoreSetItem.Values)
            {
                if(x.Head.RowId == itemId
                || x.Body.RowId == itemId
                || x.Hands.RowId == itemId
                || x.Legs.RowId == itemId
                || x.Feet.RowId == itemId
                || x.Earrings.RowId == itemId
                || x.Bracelets.RowId == itemId
                || x.Ring.RowId == itemId
                || x.Necklace.RowId == itemId
                || x.MainHand.RowId == itemId
                || x.OffHand.RowId == itemId
                )
                {
                    return true;
                }
            }
            return false;
        });
    }

    public static void CleanupOperations()
    {
        VoyageScheduler.Enabled = false;
        SchedulerMain.PluginEnabledInternal = false;
        P.TaskManager.Abort();
        Lifestream.Abort();
        MultiMode.LastLogin = 0;
        SchedulerMain.RetainerPostProcessLocked = null;
        SchedulerMain.RetainerPostprocess = [];
        SchedulerMain.CharacterPostProcessLocked = null;
        SchedulerMain.CharacterPostprocess = [];
        TaskCleanupUi.Enqueue();
    }

    public static void ValidateEnoughCeruleumTanks()
    {
        var fuelInInventory = Utils.CountItemsInInventory(10155, null, Utils.PlayerEntireInventory);
        if(fuelInInventory < 30)
        {
            Data.WorkshopEnabled = false;
            CleanupOperations();
            S.AnomalyWindow.Add($"Insufficient fuel. To ensure stable operation, you must have 30 or more ceruleum tanks, this is a hard requirement. You have only {fuelInInventory} ceruleum tanks. Please replenish your fuel. Character excluded from submarines.");
        }
    }

    public static bool HasVentureOrReadyToAssign(this OfflineRetainerData data, OfflineCharacterData characterData)
    {
        var adata = Utils.GetAdditionalData(characterData.CID, data.Name);
        return data.HasVenture || (data.Level >= 10 &&
            ((!C.DontReassign && C.EnableAssigningQuickExploration) || (adata != null && adata.EnablePlanner && adata.VenturePlan.List.Count > 0))
            );
    }

    public static byte[] GetResource(string s)
    {
        var asm = P.GetType().Assembly;
        var resourceName = asm.GetManifestResourceNames()
                                  .FirstOrDefault(n => n.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        if(resourceName == null)
        {
            return null;
        }

        using var stream = asm.GetManifestResourceStream(resourceName);
        if(stream == null)
        {
            return null;
        }

        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    public static Func<T> CreateGetter<T>(FieldInfo field)
    {
        return () => (T)field.GetValue(C);
    }
    public static int FrameDelay => 10 + C.ExtraFrameDelay;
    public static bool IsCN => Svc.ClientState.ClientLanguage == (ClientLanguage)4;
    public static int FCPoints => *(int*)((nint)AgentModule.Instance()->GetAgentByInternalId(AgentId.FreeCompanyCreditShop) + 256);
    public static float AnimationLock => Player.AnimationLock;
    public static int FCRank
    {
        get
        {
            var array = AtkStage.Instance()->AtkArrayDataHolder->GetNumberArrayData(52);
            if(array != null)
            {
                return array->IntArray[4];
            }
            return 0;
        }
    }

    public static bool CanEnqueueShutdown()
    {
        if(TryGetAddonMaster<AddonMaster._TitleMenu>(out var m) && m.IsAddonReady)
        {
            return true;
        }

        if(Player.Interactable && !GenericHelpers.IsOccupied())
        {
            return true;
        }

        return false;
    }

    public static void WriteCsv(string filePath, string[] columnNames, List<string[]> rows)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true
        };

        using var writer = new StreamWriter(filePath);
        using var csv = new CsvWriter(writer, config);
        foreach(var col in columnNames)
        {
            csv.WriteField(col);
        }
        csv.NextRecord();

        foreach(var row in rows)
        {
            foreach(var field in row)
            {
                csv.WriteField(field);
            }
            csv.NextRecord();
        }
    }

    public static void EnqueueShutdown()
    {
        if(!Svc.ClientState.IsLoggedIn)
        {
            P.TaskManager.Enqueue(() =>
            {
                if(TryGetAddonMaster<AddonMaster._TitleMenu>(out var m) && m.IsAddonReady)
                {
                    if(EzThrottler.Throttle("ShutdownGame", 5000))
                    {
                        m.Exit();
                    }
                }
            });
            P.TaskManager.EnqueueDelay(30000);
        }
        else
        {
            P.TaskManager.Enqueue(() =>
            {
                if(Player.Interactable && !IsOccupied())
                {
                    if(EzThrottler.Throttle("SendChat"))
                    {
                        Chat.ExecuteCommand("/shutdown");
                        return true;
                    }
                }
                return false;
            });
            P.TaskManager.Enqueue(() =>
            {
                var yesno = Utils.GetSpecificYesno(Lang.LogOutAndExitGame);
                if(yesno != null)
                {
                    if(EzThrottler.Throttle("ClickExit"))
                    {
                        new AddonMaster.SelectYesno((nint)yesno).Yes();
                        return true;
                    }
                }
                return false;
            });
            P.TaskManager.EnqueueDelay(30000);
        }
    }

    public static uint[] WeaponsUICategories
    {
        get
        {
            field ??= [..new List<uint>
                {
                    Range(1u, 33),
                    Range(105u, 111),
                    (uint[])[84, 87, 88, 89, 96, 97, 98, 99]
                }];
            return field;
        }
    } = null;

    public static bool IsLifestreamInstalled()
    {
        return Svc.PluginInterface.InstalledPlugins.Any(x => x.InternalName == "Lifestream" && x.IsLoaded && x.Version >= new Version("2.5.3.0"));
    }

    public static bool CanShutdownForSubs()
    {
        return C.OfflineData.Where(x => x.WorkshopEnabled && !x.ExcludeWorkshop).All(x => !x.AreAnyEnabledVesselsReturnInNext((int)(C.HoursForShutdown * 60f * 60f)));
    }

    public static void DrawLifestreamWarning(string function)
    {
        if(!Utils.IsLifestreamInstalled())
        {
            ImGuiEx.TextWrapped(EColor.RedBright, $"Lifestream plugin is not installed or not enabled. You have to install and enable it in order for {function} to work. Click here if you would like to open an instruction on how to do so.");
            if(ImGuiEx.HoveredAndClicked())
            {
                ShellStart("https://github.com/NightmareXIV/Lifestream/?tab=readme-ov-file#installation");
            }
        }
    }

    public static void NotifyIfLifestreamIsNotInstalled(string function = "this function")
    {
        ref var notification = ref Ref<IActiveNotification>.Get("Notification");
        if(!Utils.IsLifestreamInstalled())
        {
            if(notification != null)
            {
                try
                {
                    notification.DismissNow();
                }
                catch(Exception e)
                {
                    e.LogVerbose();
                }
            }
            notification = Svc.NotificationManager.AddNotification(new()
            {
                Title = "Lifestream is not installed",
                Content = $"Lifestream plugin is required to use {function}. Click here for a guide on how to install it.",
                InitialDuration = TimeSpan.FromSeconds(60),
                Type = NotificationType.Error,
                Minimized = false,
            });
            notification.Click += delegate
            {
                ShellStart("https://github.com/NightmareXIV/Lifestream/?tab=readme-ov-file#installation");
                Ref<IActiveNotification>.Get("Notification")?.DismissNow();
            };
        }
    }

    public static void DrawLifestreamAvailabilityIndicator()
    {
        ImGuiEx.PluginAvailabilityIndicator([new("Lifestream", new Version("2.5.3.0"))]);
    }

    public static long GetDaysSinceUtcStart()
    {
        DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        DateTime now = DateTime.UtcNow;

        var days = (long)(now - epoch).TotalDays;
        return days;
    }

    public static uint[] ArmorsUICategories
    {
        get
        {
            field ??= [..new List<uint>
                {
                    Range(34u, 38),
                    Range(40u, 43)
                }];
            return field;
        }
    } = null;

    extension(InventoryManagementSettings thisRef)
    {
        public bool AddItemToList(IMListKind kind, uint item, out string error)
        {
            error = null;
            var data = ExcelItemHelper.Get(item);
            if(data == null)
            {
                error = $"Item with identifier {item} is invalid";
                return false;
            }
            else if(kind == IMListKind.Protect)
            {
                thisRef.IMAutoVendorHard.Remove(item);
                thisRef.IMAutoVendorSoft.Remove(item);
                thisRef.IMAutoVendorHardIgnoreStack.Remove(item);
                thisRef.IMDiscardList.Remove(item);
                thisRef.IMDiscardIgnoreStack.Remove(item);
                thisRef.IMDesynth.Remove(item);
                if(!thisRef.IMProtectList.Contains(item))
                {
                    thisRef.IMProtectList.Add(item);
                    return true;
                }
                else
                {
                    error = $"Item {data.GetName()} is already present in protection list";
                    return false;
                }
            }
            else if(kind == IMListKind.SoftSell)
            {
                if(Utils.ItemsBannedFromSelling.Contains(item))
                {
                    error = $"Item {data.GetName()} can not be sold";
                    return false;
                }
                if(thisRef.IMProtectList.Contains(item))
                {
                    error = $"Item {data.GetName()} is protected";
                    return false;
                }
                else
                {
                    //thisRef.IMAutoVendorHard.Remove(item);
                    //thisRef.IMAutoVendorHardIgnoreStack.Remove(item);
                    //thisRef.IMDiscardList.Remove(item);
                    //thisRef.IMDiscardIgnoreStack.Remove(item);
                    //thisRef.IMDesynth.Remove(item);
                    if(!thisRef.IMAutoVendorSoft.Contains(item))
                    {
                        thisRef.IMAutoVendorSoft.Add(item);
                        return true;
                    }
                    else
                    {
                        error = $"Item {data.GetName()} is already present in quick venture sell list";
                        return false;
                    }
                }
            }
            else if(kind == IMListKind.HardSell)
            {
                if(thisRef.IMProtectList.Contains(item))
                {
                    error = $"Item {data.GetName()} is protected";
                    return false;
                }
                if(Utils.ItemsBannedFromSelling.Contains(item))
                {
                    error = $"Item {data.GetName()} can not be sold";
                    return false;
                }
                else
                {
                    thisRef.IMAutoVendorSoft.Remove(item);
                    thisRef.IMDiscardList.Remove(item);
                    thisRef.IMDiscardIgnoreStack.Remove(item);
                    thisRef.IMDesynth.Remove(item);
                    if(!thisRef.IMAutoVendorHard.Contains(item))
                    {
                        thisRef.IMAutoVendorHard.Add(item);
                        return true;
                    }
                    else
                    {
                        error = $"Item {data.GetName()} is already present in unconditional sell list";
                        return false;
                    }
                }
            }
            else if(kind == IMListKind.Discard)
            {
                if(Utils.ItemsBannedFromDiscarding.Contains(item))
                {
                    error = $"Item {data.GetName()} can not be discarded";
                    return false;
                }
                if(thisRef.IMProtectList.Contains(item))
                {
                    error = $"Item {data.GetName()} is protected";
                    return false;
                }
                else
                {
                    thisRef.IMAutoVendorSoft.Remove(item);
                    thisRef.IMAutoVendorHard.Remove(item);
                    thisRef.IMAutoVendorHardIgnoreStack.Remove(item);
                    thisRef.IMDesynth.Remove(item);
                    if(!thisRef.IMDiscardList.Contains(item))
                    {
                        thisRef.IMDiscardList.Add(item);
                        return true;
                    }
                    else
                    {
                        error = $"Item {data.GetName()} is already present in discard list";
                        return false;
                    }
                }
            }
            else if(kind == IMListKind.Desynth)
            {
                if(thisRef.IMProtectList.Contains(item))
                {
                    error = $"Item {data.GetName()} is protected";
                    return false;
                }
                else
                {
                    thisRef.IMAutoVendorSoft.Remove(item);
                    thisRef.IMAutoVendorHard.Remove(item);
                    thisRef.IMAutoVendorHardIgnoreStack.Remove(item);
                    thisRef.IMDiscardList.Remove(item);
                    thisRef.IMDiscardIgnoreStack.Remove(item);
                    if(!thisRef.IMDiscardList.Contains(item))
                    {
                        thisRef.IMDiscardList.Add(item);
                        return true;
                    }
                    else
                    {
                        error = $"Item {data.GetName()} is already present in desynthesis list";
                        return false;
                    }
                }
            }
            else
            {
                error = $"Invalid command {kind}";
                return false;
            }
        }
    }

    extension(OfflineCharacterData thisRef)
    {
        public string NameWithWorld => $"{thisRef.Name}@{thisRef.World}";
        public string NameWithWorldCensored => Censor.Character(thisRef.NameWithWorld);

        public void ClearFCData()
        {
            thisRef.OfflineAirshipData.Clear();
            thisRef.OfflineSubmarineData.Clear();
            thisRef.AdditionalAirshipData.Clear();
            thisRef.AdditionalSubmarineData.Clear();
            thisRef.FCID = 0;
            C.FCData.Where(x => x.Value.HolderChara == thisRef.CID).Each(x => x.Value.HolderChara = 0);
        }

        public object? GetOrderValue(RetainersVisualOrder order)
        {
            return order switch
            {
                RetainersVisualOrder.Region_JP => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.JP,
                RetainersVisualOrder.Region_NA => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.NA,
                RetainersVisualOrder.Region_EU => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.EU,
                RetainersVisualOrder.Region_OC => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.OC,
                RetainersVisualOrder.DataCenter => ExcelWorldHelper.Get(thisRef.World)?.DataCenter.RowId ?? 0,
                RetainersVisualOrder.Inventory_Slots => (int)thisRef.InventorySpace,
                RetainersVisualOrder.Ventures => (int)thisRef.Ventures,
                RetainersVisualOrder.World => thisRef.World,
                RetainersVisualOrder.Name => thisRef.Name,
                _ => null
            };
        }

        public object? GetOrderValue(DeployablesVisualOrder order)
        {
            return order switch
            {
                DeployablesVisualOrder.Region_JP => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.JP,
                DeployablesVisualOrder.Region_NA => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.NA,
                DeployablesVisualOrder.Region_EU => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.EU,
                DeployablesVisualOrder.Region_OC => ExcelWorldHelper.Get(thisRef.World)?.GetRegion() != ExcelWorldHelper.Region.OC,
                DeployablesVisualOrder.DataCenter => ExcelWorldHelper.Get(thisRef.World)?.DataCenter.RowId ?? 0,
                DeployablesVisualOrder.Inventory_Slots => (int)thisRef.InventorySpace,
                DeployablesVisualOrder.Ceruleum => (int)thisRef.Ceruleum,
                DeployablesVisualOrder.Repair_Kits => (int)thisRef.RepairKits,
                DeployablesVisualOrder.World => thisRef.World,
                DeployablesVisualOrder.Name => thisRef.Name,
                _ => null
            };
        }

        public bool IsLockedOut()
        {
            var world = ExcelWorldHelper.Get(thisRef.WorldOverride ?? thisRef.World);
            if(world != null)
            {
                return DateTimeOffset.Now.ToUnixTimeSeconds() < C.LockoutTime.SafeSelect(world.Value.GetRegion(), 0);
            }
            return false;
        }

        public bool ShouldWaitForAllWhenLoggedIn()
        {
            return C.MultiModeWorkshopConfiguration.WaitForAllLoggedIn && (C.MultiModeWorkshopConfiguration.MultiWaitForAll || thisRef.MultiWaitForAllDeployables);
        }

        public bool GetAllowFcTeleportForRetainers()
        {
            return thisRef.IsTeleportEnabled() && thisRef.GetIsTeleportEnabledForRetainers() && (thisRef.TeleportOptionsOverride.RetainersFC ?? C.GlobalTeleportOptions.RetainersFC);
        }

        public bool GetAllowPrivateTeleportForRetainers()
        {
            return thisRef.IsTeleportEnabled() && thisRef.GetIsTeleportEnabledForRetainers() && (thisRef.TeleportOptionsOverride.RetainersPrivate ?? C.GlobalTeleportOptions.RetainersPrivate);
        }

        public bool GetAllowSharedTeleportForRetainers()
        {
            return thisRef.IsTeleportEnabled() && thisRef.GetIsTeleportEnabledForRetainers() && (thisRef.TeleportOptionsOverride.RetainersShared ?? C.GlobalTeleportOptions.RetainersShared);
        }

        public bool GetAllowApartmentTeleportForRetainers()
        {
            return thisRef.IsTeleportEnabled() && thisRef.GetIsTeleportEnabledForRetainers() && (thisRef.TeleportOptionsOverride.RetainersApartment ?? C.GlobalTeleportOptions.RetainersApartment);
        }

        public bool GetAllowFcTeleportForSubs()
        {
            return thisRef.IsTeleportEnabled() && (thisRef.TeleportOptionsOverride.Deployables ?? C.GlobalTeleportOptions.Deployables);
        }

        public bool IsTeleportEnabled()
        {
            return thisRef.TeleportOptionsOverride.Enabled ?? C.GlobalTeleportOptions.Enabled;
        }

        public bool GetIsTeleportEnabledForRetainers()
        {
            return thisRef.TeleportOptionsOverride.Retainers ?? C.GlobalTeleportOptions.Retainers;
        }

        public bool GetAreTeleportSettingsOverriden()
        {
            return thisRef.TeleportOptionsOverride.Deployables != null
                || thisRef.TeleportOptionsOverride.Enabled != null
                || thisRef.TeleportOptionsOverride.Retainers != null
                || thisRef.TeleportOptionsOverride.RetainersApartment != null
                || thisRef.TeleportOptionsOverride.RetainersFC != null
                || thisRef.TeleportOptionsOverride.RetainersPrivate != null;
        }

        public InventoryManagementSettings GetIMSettings(bool raw = false)
        {
            PluginLog.Trace($"Cleanup plan: {thisRef.InventoryCleanupPlan}");
            if(C.AdditionalIMSettings.TryGetFirst(x => x.GUID == thisRef.InventoryCleanupPlan, out var plan))
            {
                PluginLog.Trace($"Cleanup plan found: {plan.DisplayName} - {plan.GUID}");
                if(!raw && (plan.AdditionModeProtectList || plan.AdditionModeSoftSellList || plan.AdditionModeHardSellList))
                {
                    var newPlan = plan.DSFClone();
                    if(plan.AdditionModeProtectList)
                    {
                        foreach(var x in C.DefaultIMSettings.IMProtectList)
                        {
                            if(!newPlan.IMProtectList.Contains(x))
                            {
                                newPlan.IMProtectList.Add(x);
                            }
                        }
                    }
                    if(plan.AdditionModeSoftSellList)
                    {
                        foreach(var x in C.DefaultIMSettings.IMAutoVendorSoft)
                        {
                            if(!newPlan.IMAutoVendorSoft.Contains(x))
                            {
                                newPlan.IMAutoVendorSoft.Add(x);
                            }
                        }
                    }
                    if(plan.AdditionModeDesynthList)
                    {
                        foreach(var x in C.DefaultIMSettings.IMDesynth)
                        {
                            if(!newPlan.IMDesynth.Contains(x))
                            {
                                newPlan.IMDesynth.Add(x);
                            }
                        }
                    }
                    if(plan.AdditionModeHardSellList)
                    {
                        foreach(var x in C.DefaultIMSettings.IMAutoVendorHard)
                        {
                            if(!newPlan.IMAutoVendorHard.Contains(x))
                            {
                                newPlan.IMAutoVendorHard.Add(x);
                                if(C.DefaultIMSettings.IMAutoVendorHardIgnoreStack.Contains(x))
                                {
                                    newPlan.IMAutoVendorHardIgnoreStack.Add(x);
                                }
                            }
                        }
                    }
                    if(plan.AdditionModeDiscardList)
                    {
                        foreach(var x in C.DefaultIMSettings.IMDiscardList)
                        {
                            if(!newPlan.IMDiscardList.Contains(x))
                            {
                                newPlan.IMDiscardList.Add(x);
                                if(C.DefaultIMSettings.IMDiscardIgnoreStack.Contains(x))
                                {
                                    newPlan.IMDiscardIgnoreStack.Add(x);
                                }
                            }
                        }
                    }
                    return newPlan;
                }
                else
                {
                    return plan;
                }
            }
            else
            {
                PluginLog.Trace("Default IM settings");
                return C.DefaultIMSettings;
            }
        }

        public IEnumerable<InventoryType> GetDiscardableInventories()
        {
            return [.. PlayerInvetoriesWithCrystals, .. Data.GetIMSettings().AllowSellFromArmory ? PlayerArmory : []];
        }
    }

    public static bool InventoryContainsDiscardableItems()
    {
        var imPlan = Data.GetIMSettings();
        if(imPlan == null)
        {
            return false;
        }
        foreach(var item in imPlan.IMDiscardList)
        {
            var cnt = CountItemsInInventory(item, null, Data.GetDiscardableInventories(), slot => imPlan.IMDiscardIgnoreStack.Contains(slot.ItemId) || slot.Quantity < imPlan.IMDiscardStackLimit);
            if(cnt > 0)
            {
                return true;
            }
        }
        return false;
    }

    public static void ExecuteDiscardSafely(InventoryType type, int slotIndex, uint expectedItem, bool simulate = false)
    {
        var imPlan = Data.GetIMSettings() ?? throw new NullReferenceException();
        var inventory = InventoryManager.Instance();
        var cont = inventory->GetInventoryContainer(type);
        if(cont->IsLoaded)
        {
            var slot = &cont->Items[slotIndex];
            if(slot->ItemId == expectedItem)
            {
                if(imPlan.IMProtectList.Contains(slot->ItemId))
                {
                    DuoLog.Warning($"Requested discard of slot {type}[{slotIndex}], item {ExcelItemHelper.GetName(expectedItem)}, is protected, can not discard");
                }
                else if(Utils.ItemsBannedFromDiscarding.Contains(slot->ItemId))
                {
                    DuoLog.Warning($"Requested discard of slot {type}[{slotIndex}], item {ExcelItemHelper.GetName(expectedItem)}, is protected by default, can not discard");
                }
                else
                {
                    if(imPlan.IMDry)
                    {
                        DuoLog.Warning($"Would discard {(nint)slot:X} {ExcelItemHelper.GetName(slot->ItemId, true)} x{slot->Quantity}, {type}[{slotIndex}]");
                    }
                    else
                    {
                        ExecuteDiscardUnsafe(slot, type, slotIndex);
                    }
                }
            }
            else
            {
                DuoLog.Warning($"Requested discard of slot {type}[{slotIndex}], expected item {ExcelItemHelper.GetName(expectedItem)}, contained {slotIndex}, can not discard");
            }
        }
    }

    private static void ExecuteDiscardUnsafe(InventoryItem* ptr, InventoryType type, int slotIndex)
    {
        AgentInventoryContext.Instance()->DiscardItem(ptr, type, slotIndex, 0);
    }

    public static bool DoesInventoryHaveMatchingItems(this EntrustPlan plan)
    {
        if(plan.Duplicates)
        {
            return true;
        }

        var types = (InventoryType[])[.. Utils.PlayerInvetoriesWithCrystals, .. plan.AllowEntrustFromArmory ? Utils.PlayerArmory : []];
        foreach(var x in plan.EntrustCategories)
        {
            foreach(var inv in types)
            {
                var cont = InventoryManager.Instance()->GetInventoryContainer(inv);
                for(var i = 0; i < cont->Size; i++)
                {
                    var item = cont->Items[i];
                    if(item.ItemId > 0 && item.Quantity > 0 && (!plan.ExcludeProtected || !IsProtected(item.ItemId)) && Svc.Data.GetExcelSheet<Item>().TryGetRow(item.ItemId, out var data))
                    {
                        if(data.ItemUICategory.RowId == x.ID)
                        {
                            var cnt = Utils.CountItemsInInventory(item.ItemId, null, types);
                            if(cnt > x.AmountToKeep)
                            {
                                PluginLog.Debug($"DoesInventoryHaveMatchingItems: Found category: {data.ItemUICategory.ValueNullable?.Name} ({data.ItemUICategory.RowId}) count: {cnt}>{x.AmountToKeep} from item {data.GetName(true)}");
                                return true;
                            }
                        }
                    }
                }
            }
        }
        foreach(var x in plan.EntrustItems)
        {
            var cnt = Utils.CountItemsInInventory(x, null, types);
            if(cnt > plan.EntrustItemsAmountToKeep.SafeSelect(x))
            {
                PluginLog.Debug($"DoesInventoryHaveMatchingItems: Found item: {ExcelItemHelper.GetName(x, true)}, amount {cnt}>{plan.EntrustItemsAmountToKeep.SafeSelect(x)}");
                return true;
            }
        }
        return false;
    }

    public static int CountItemsInInventory(uint id, bool? hq, IEnumerable<InventoryType> inventories, Predicate<InventoryItem> itemPredicate = null)
    {
        var ret = 0;
        foreach(var inventory in inventories)
        {
            var inv = InventoryManager.Instance()->GetInventoryContainer(inventory);
            for(var i = 0; i < inv->Size; i++)
            {
                var slot = inv->Items[i];
                if(itemPredicate == null || itemPredicate(slot))
                {
                    var itemId = slot.ItemId;
                    var itemHq = slot.Flags.HasFlag(InventoryItem.ItemFlags.HighQuality);
                    if((hq == null || itemHq == hq) && itemId == id)
                    {
                        ret += (int)slot.Quantity;
                    }
                }
            }
        }
        return ret;
    }

    public static List<OfflineCharacterData> ApplyOrder<TOrder>(this List<OfflineCharacterData> source, List<TOrder> orders)
    {
        if(typeof(TOrder) == typeof(RetainersVisualOrder) && (!C.EnableRetainerSort || C.RetainersVisualOrders.Count == 0))
        {
            return source;
        }

        if(typeof(TOrder) == typeof(DeployablesVisualOrder) && (!C.EnableDeployablesSort || C.DeployablesVisualOrders.Count == 0))
        {
            return source;
        }

        var ascending = true;
        IOrderedEnumerable<OfflineCharacterData> ordered = null;

        foreach(var order in orders)
        {
            object selector(OfflineCharacterData data)
            {
                return order switch
                {
                    RetainersVisualOrder retainers => data.GetOrderValue(retainers),
                    DeployablesVisualOrder deployables => data.GetOrderValue(deployables),
                    _ => null
                };
            }

            if(ordered == null)
            {
                if(ascending)
                {
                    ordered = source.OrderBy(selector);
                }
                else
                {
                    ordered = source.OrderByDescending(selector);
                }
            }
            else
            {
                if(ascending)
                {
                    ordered = ordered.ThenBy(selector);
                }
                else
                {
                    ordered = ordered.ThenByDescending(selector);
                }
            }
        }

        return ordered?.ToList() ?? [.. source];
    }

    extension(GCExchangePlan plan)
    {
        public string DisplayName
        {
            get
            {
                if(plan.Name != "")
                {
                    return plan.Name;
                }

                return $"Unnamed Plan {plan.GUID.GetDisplayTag()}";
            }
        }

        public void Validate()
        {
            foreach(var x in plan.Items)
            {
                if(!SharedGCExchangeListings.ContainsKey(x.ItemID))
                {
                    new TickScheduler(() => plan.Items.Remove(x));
                }
                if(x.Data.ValueNullable != null && x.Data.Value.IsUnique)
                {
                    x.Quantity.ValidateRange(0, 1);
                }
            }
        }
    }

    extension(InventoryManagementSettings plan)
    {
        public string DisplayName
        {
            get
            {
                if(plan.Name != "")
                {
                    return plan.Name;
                }

                return $"Unnamed Plan {plan.GUID.GetDisplayTag()}";
            }
        }
    }

    public static GCExchangePlan GetGCExchangePlanWithOverrides()
    {
        if(C.AdditionalGCExchangePlans.TryGetFirst(x => x.GUID == Data.ExchangePlan, out var plan))
        {
            return plan;
        }
        return C.DefaultGCExchangePlan;
    }

    public static bool IsProtected(this Item item)
    {
        return Data.GetIMSettings().IMProtectList.Contains(item.RowId);
    }

    public static bool IsProtected(uint item)
    {
        return Data.GetIMSettings().IMProtectList.Contains(item);
    }

    public static Dictionary<uint, GCExchangeListingMetadata> GetCurrentlyAvailableSharedExchangeListings()
    {
        var gc = Svc.ClientState.TerritoryType switch
        {
            MainCities.New_Gridania => GrandCompany.TwinAdder,
            MainCities.Uldah_Steps_of_Nald => GrandCompany.ImmortalFlames,
            MainCities.Limsa_Lominsa_Upper_Decks => GrandCompany.Maelstrom,
            _ => throw new InvalidOperationException("Could not determite accessed grand company")
        };
        return SharedGCExchangeListings.Where(x => x.Value.Companies.Contains(gc)).ToDictionary();
    }

    public static Dictionary<uint, GCExchangeListingMetadata> SharedGCExchangeListings
    {
        get
        {
            if(field == null)
            {
                field = [];
                Dictionary<uint, List<GCExchangeListingMetadata>> listings = [];
                foreach(var x in Svc.Data.GetExcelSheet<GCScripShopCategory>())
                {
                    var items = Svc.Data.GetSubrowExcelSheet<GCScripShopItem>();
                    if(x.RowId < items.Count && x.GrandCompany.RowId > 0)
                    {
                        var list = listings.GetOrCreate(x.GrandCompany.RowId, []);
                        var sub = items[x.RowId];
                        foreach(var entry in sub)
                        {
                            if(!entry.Item.RowId.EqualsAny(0u, 6017u, 6018u, 6019u) && entry.Item.ValueNullable != null)
                            {
                                list.Add(new()
                                {
                                    Category = (GCExchangeCategoryTab)(x.SubCategory - 1),
                                    ItemID = entry.Item.RowId,
                                    MinPurchaseRank = entry.RequiredGrandCompanyRank.RowId,
                                    Seals = entry.CostGCSeals,
                                });
                            }
                        }
                    }
                }
                foreach(var listing in listings)
                {
                    foreach(var x in listing.Value)
                    {
                        field.TryAdd(x.ItemID, x);
                        for(uint i = 1; i <= 3; i++)
                        {
                            if(listings[i].Contains(x))
                            {
                                field[x.ItemID].Companies.Add((GrandCompany)i);
                            }
                        }
                    }
                }
            }
            return field;
        }
    }

    public static readonly string[] GCRanks = [
        "",
        "Private Third Class",
        "Private Second Class",
        "Private First Class",
        "Corporal",
        "Sergeant Third Class",
        "Sergeant Second Class",
        "Sergeant First Class",
        "Chief Sergeant",
        "Second Lieutenant",
        "First Lieutenant",
        "Captain",
        "Second Commander",
        "First Commander",
        "High Commander",
        "Rear Marshal",
        "Vice Marshal",
        "Marshal",
        "Grand Marshal",
        "Champion",
    ];

    public static MultiModeType GetActiveMultiModeType()
    {
        if(MultiMode.SingleMultiMode != null)
        {
            return MultiMode.SingleMultiModeType ?? C.MultiModeType;
        }
        return C.MultiModeType;
    }

    public static bool ShouldSkipNPCVendor()
    {
        if(!Data.GetIMSettings().IMSkipVendorIfRetainer)
        {
            return false;
        }

        if(!Data.GetIMSettings().IMEnableAutoVendor)
        {
            return false;
        }

        if(GetActiveMultiModeType() == MultiModeType.Submersibles)
        {
            return false;
        }

        if(Data == null)
        {
            return false;
        }

        if(!Data.Enabled)
        {
            return false;
        }

        if(Data.GetEnabledRetainers().Length == 0)
        {
            return false;
        }

        return true;
    }

    private static bool IsNullOrEmpty(this string s)
    {
        return GenericHelpers.IsNullOrEmpty(s);
    }

    public static void EnsureEnhancedLoginIsOff()
    {
        /*try
        {
            if(Svc.PluginInterface.InstalledPlugins.Any(x => x.InternalName == "HaselTweaks" && x.IsLoaded))
            {
                if(DalamudReflector.TryGetDalamudPlugin("HaselTweaks", out var instance, out var context, false, true))
                {
                    var configWindow = ReflectionHelper.CallStatic(context.Assemblies, "HaselCommon.Service", [], "Get", ["HaselTweaks.Windows.PluginWindow"], []);
                    var tweaks = (System.Collections.IEnumerable)configWindow.GetFoP("Tweaks");
                    foreach(var x in tweaks)
                    {
                        if(x.GetFoP<string>("InternalName") == "EnhancedLoginLogout" && x.GetFoP<int>("Status") == 5)
                        {
                            configWindow.GetFoP("TweakManager").Call("UserDisableTweak", [x], true);
                            new PopupWindow(() =>
                            {
                                ImGuiEx.Text($"""
                                    Enhanced Login/Logout from HaselTweaks plugin has been detected.
                                    It is not compatible with AutoRetainer and has been disabled.
                                    """);
                            });
                        }
                    }
                }
            }
        }
        catch(Exception e)
        {
            e.Log();
        }*/
    }

    public static void EnqueueVendorItemsByRetainer()
    {
        for(var i = 0; i < GameRetainerManager.Count; i++)
        {
            var ret = GameRetainerManager.Retainers[i];
            if(ret.Available)
            {
                P.TaskManager.Enqueue(() => RetainerListHandlers.SelectRetainerByName(ret.Name.ToString()));
                TaskVendorItems.Enqueue();

                if(C.RetainerMenuDelay > 0)
                {
                    TaskWaitSelectString.Enqueue(C.RetainerMenuDelay);
                }
                P.TaskManager.Enqueue(RetainerHandlers.SelectQuit);
                P.TaskManager.Enqueue(RetainerHandlers.ConfirmCantBuyback);
                break;
            }
        }
    }

    public static long GetRemainingSessionMiliSeconds()
    {
        return P.TimeLaunched[0] + (3 * 24 * 60 * 60 * 1000) - DateTimeOffset.Now.ToUnixTimeMilliseconds();
    }

    /// <summary>
    /// regular retainer inventories
    /// </summary>
    public static InventoryType[] RetainerInventories => field ??= [InventoryType.RetainerPage1, InventoryType.RetainerPage2, InventoryType.RetainerPage3, InventoryType.RetainerPage4, InventoryType.RetainerPage5, InventoryType.RetainerPage6, InventoryType.RetainerPage7];

    /// <summary>
    /// regular inventories with crystals
    /// </summary>
    public static InventoryType[] RetainerInventoriesWithCrystals => field ??= [.. RetainerInventories, InventoryType.RetainerCrystals];

    /// <summary>
    /// regular inventories
    /// </summary>
    public static InventoryType[] PlayerInvetories => field ??= [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    /// <summary>
    /// regular inventories, crystals
    /// </summary>
    public static InventoryType[] PlayerInvetoriesWithCrystals => field ??= [.. PlayerInvetories, InventoryType.Crystals];

    /// <summary>
    /// only armory inventories
    /// </summary>
    public static InventoryType[] PlayerArmory => field ??= [InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody, InventoryType.ArmoryHands, InventoryType.ArmoryWaist, InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings, InventoryType.ArmorySoulCrystal, InventoryType.ArmoryMainHand];

    /// <summary>
    /// regular, armory, equipped items
    /// </summary>
    public static InventoryType[] PlayerEntireInventory => field ??= [.. PlayerInvetories, .. PlayerArmory, InventoryType.EquippedItems];

    /// <summary>
    /// regular and armory
    /// </summary>
    public static InventoryType[] PlayerInventoryWithArmory => field ??= [.. PlayerInvetories, .. PlayerArmory];

    /// <summary>
    /// regular, crystals, market
    /// </summary>
    public static InventoryType[] RetainerEntireInventory => field ??= [.. RetainerInventoriesWithCrystals, InventoryType.RetainerMarket, InventoryType.RetainerEquippedItems];

    public static InventoryType[] GetAllowedInventories(this EntrustPlan plan)
    {
        return plan.AllowEntrustFromArmory ? [.. PlayerInvetoriesWithCrystals, .. PlayerArmory] : PlayerInvetoriesWithCrystals;
    }

    public static List<(uint ID, uint Quantity)> GetCapturedInventoryState(IEnumerable<InventoryType> inventoryTypes)
    {
        var ret = new List<(uint ID, uint Quantity)>();
        foreach(var type in inventoryTypes)
        {
            var inv = InventoryManager.Instance()->GetInventoryContainer(type);
            for(var i = 0; i < inv->Size; i++)
            {
                var item = InventoryManager.Instance()->GetInventorySlot(type, i);
                ret.Add((item->ItemId, (uint)item->Quantity));
            }
        }
        return ret;
    }

    /// <summary>
    /// Request all unique items from select inventories
    /// </summary>
    /// <param name="inventoryTypes"></param>
    /// <returns></returns>
    public static HashSet<uint> GetItemsInInventory(IEnumerable<InventoryType> inventoryTypes)
    {
        var ret = new HashSet<uint>();
        foreach(var type in inventoryTypes)
        {
            var inv = InventoryManager.Instance()->GetInventoryContainer(type);
            for(var i = 0; i < inv->Size; i++)
            {
                var item = InventoryManager.Instance()->GetInventorySlot(type, i);
                if(item->ItemId != 0)
                {
                    ret.Add(item->ItemId);
                }
            }
        }
        return ret;
    }

    /// <summary>
    /// Gets total item count of certain item across all inventories
    /// </summary>
    /// <param name="inventoryTypes"></param>
    /// <param name="itemId"></param>
    /// <returns></returns>
    public static int GetItemCount(IEnumerable<InventoryType> inventoryTypes, uint itemId)
    {
        var ret = 0;
        foreach(var type in inventoryTypes)
        {
            var inv = InventoryManager.Instance()->GetInventoryContainer(type);
            for(var i = 0; i < inv->Size; i++)
            {
                var item = InventoryManager.Instance()->GetInventorySlot(type, i);
                if(item->ItemId == itemId)
                {
                    ret += (int)item->Quantity;
                }
            }
        }
        return ret;
    }

    public static bool ContainsItem(this InventoryType type, uint item, bool? isHq = null)
    {
        var im = InventoryManager.Instance();
        var inv = im->GetInventoryContainer(type);
        for(var i = 0; i < inv->Size; i++)
        {
            var slot = inv->Items[i];
            if(slot.ItemId == item && (isHq == null || isHq == slot.Flags.HasFlag(InventoryItem.ItemFlags.HighQuality)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Gets amount of items that can fit into inventories
    /// </summary>
    /// <param name="inventoryTypes"></param>
    /// <param name="itemId"></param>
    /// <param name="isHq"></param>
    /// <returns></returns>
    public static uint GetAmountThatCanFit(IEnumerable<InventoryType> inventoryTypes, uint itemId, bool isHq, out List<string> debugData)
    {
        uint ret = 0;
        var data = ExcelItemHelper.Get(itemId);
        debugData = [];
        if(data == null)
        {
            return 0;
        }

        if(data.Value.IsUnique)
        {
            if(inventoryTypes.ContainsAny(Utils.PlayerEntireInventory))
            {
                if(Utils.PlayerEntireInventory.Any(i => i.ContainsItem(itemId, null)))
                {
                    return 0;
                }
            }
            if(inventoryTypes.ContainsAny(Utils.RetainerEntireInventory))
            {
                if(Utils.RetainerEntireInventory.Any(i => i.ContainsItem(itemId, null)))
                {
                    return 0;
                }
            }
        }
        if(data.Value.ItemUICategory.RowId == 59)//crystal special handling
        {
            foreach(var type in inventoryTypes)
            {
                var inv = InventoryManager.Instance()->GetInventoryContainer(type);
                for(var i = 0; i < inv->Size; i++)
                {
                    var item = InventoryManager.Instance()->GetInventorySlot(type, i);
                    if(item->ItemId == itemId)
                    {
                        ret += (uint)(data.Value.StackSize - item->Quantity);
                        debugData.Add($"[TED] [CrystalDebugData] in {type} slot {i} found incomplete stack: {ExcelItemHelper.GetName(itemId, true)} q={item->Quantity} canFit={ret}");
                        return ret;
                    }
                }
            }
            return data.Value.StackSize;
        }
        else
        {
            foreach(var type in inventoryTypes)
            {
                if(type.EqualsAny(InventoryType.Crystals, InventoryType.RetainerCrystals))
                {
                    continue;
                }

                var inv = InventoryManager.Instance()->GetInventoryContainer(type);
                for(var i = 0; i < inv->Size; i++)
                {
                    var item = InventoryManager.Instance()->GetInventorySlot(type, i);
                    if(item->ItemId == itemId && item->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality) == isHq && !item->Flags.HasFlag(InventoryItem.ItemFlags.Collectable))
                    {
                        if(data.Value.IsUnique)
                        {
                            return 0;
                        }

                        debugData.Add($"[TED] [DebugData] in {type} slot {i} found incomplete stack: {ExcelItemHelper.GetName(itemId, true)} q={item->Quantity} canFit={ret}");
                        ret += (uint)(data.Value.StackSize - item->Quantity);
                    }
                    else if(item->ItemId == 0)
                    {
                        debugData.Add($"[TED] [DebugData] in {type} slot {i} is empty, canFit={data.Value.StackSize}");
                        ret += data.Value.StackSize;
                    }
                }
            }
        }
        return ret;
    }

    public static bool IsItemSellableByHardList(uint item, int quantity, uint? condition)
    {
        PluginLog.Trace($"IsItemSellableByHardList: {ExcelItemHelper.GetName(item)} x{quantity}");
        if(Utils.ShouldExcludeItemByMirageOrCabinet(item, condition))
        {
            return false;
        }

        PluginLog.Trace($"Step 1");
        if(Data.GetIMSettings().IMProtectList.Contains(item))
        {
            return false;
        }

        PluginLog.Trace($"Step 2");
        if(Data.GetIMSettings().IMAutoVendorHard.Contains(item))
        {
            PluginLog.Trace($"Step 3 : {Data.GetIMSettings().IMAutoVendorHardIgnoreStack.Select(x => ExcelItemHelper.GetName(x, true)).Print()}");
            if(Data.GetIMSettings().IMAutoVendorHardIgnoreStack.Contains(item))
            {
                return true;
            }

            var ret = quantity < Data.GetIMSettings().IMAutoVendorHardStackLimit;
            PluginLog.Trace($"Step 4 ({ret})");
            return ret;
        }
        else
        {
            return false;
        }
    }

    public static bool? WaitForScreen()
    {
        return IsScreenReady();
    }

    internal static void ExtraLog(string s)
    {
        if(C.ExtraDebug)
        {
            DebugLog(s);
        }
    }

    internal static bool ContainsAllItems<T>(this IEnumerable<T> a, IEnumerable<T> b)
    {
        return !b.Except(a).Any();
    }

    internal static float Random { get; private set; } = 1f;
    internal static void RegenerateRandom()
    {
        Random = (float)new Random().NextDouble();
        DebugLog($"Random regenerated: {Random}");
    }

    internal static bool MultiModeOrArtisan => MultiMode.Active || (SchedulerMain.PluginEnabled && SchedulerMain.Reason == PluginEnableReason.Artisan);
    internal static bool IsBusy => IsAROnlyBusy || Lifestream.IsBusy();
    internal static bool IsAROnlyBusy => P.TaskManager.IsBusy || AutoGCHandin.Operation;
    internal static AtkValue ZeroAtkValue = new() { Type = 0, Int = 0 };

    internal static IEnumerable<string> GetEObjNames(params uint[] values)
    {
        foreach(var x in values)
        {
            yield return Svc.Data.GetExcelSheet<EObjName>().GetRow(x).Singular.GetText();
        }
    }

    internal static float GetGCSealMultiplier()
    {
        var ret = 1f;
        if(Player.Available)
        {
            if(Player.Object.StatusList.TryGetFirst(x => x.StatusId == 414, out var s))
            {
                ret = 1f + ((float)s.Param / 100f);
            }

            if(Player.Object.StatusList.Any(x => x.StatusId == 1078))
            {
                ret = 1.15f;
            }
        }
        return ret > 1f ? ret : 1f;
    }

    internal static bool TryGetCharacterIndex(string name, uint world, out int index)
    {
        index = GetCharacterNames().IndexOf((name, (ushort)world));
        return index >= 0;
    }

    internal static List<CharaData> GetCharacterNames()
    {
        List<CharaData> ret = [];
        /*var data = CSFramework.Instance()->UIModule->GetRaptureAtkModule()->AtkModule.GetStringArrayData(1);
        if (data != null)
        {
            for (int i = 60; i < data->AtkArrayData.Size; i++)
            {
                if (data->StringArray[i] == null) break;
                var item = data->StringArray[i];
                if (item != null)
                {
                    var str = MemoryHelper.ReadSeStringNullTerminated((nint)item).GetText();
                    if (str == "") break;
                    ret.Add(str);
                }
            }
        }*/
        var agent = AgentLobby.Instance();
        if(agent->AgentInterface.IsAgentActive())
        {
            var charaSpan = agent->LobbyData.CharaSelectEntries.AsSpan();
            for(var i = 0; i < charaSpan.Length; i++)
            {
                var s = charaSpan[i];
                ret.Add(($"{s.Value->Name.Read()}", s.Value->HomeWorldId));
            }
        }
        return ret;
    }

    internal static string FancyDigits(this int n)
    {
        return n.ToString().ReplaceByChar(Lang.Digits.Normal, Lang.Digits.GameFont);
    }

    internal static int GetJobLevel(this OfflineCharacterData data, uint job)
    {
        var d = Svc.Data.GetExcelSheet<ClassJob>().GetRowOrDefault(job);
        if(d != null)
        {
            try
            {
                return data.ClassJobLevelArray.SafeSelect(d.Value.ExpArrayIndex);
            }
            catch(Exception) { }
        }
        return 0;
    }

    internal static OfflineCharacterData GetCurrentCharacterData()
    {
        return C.OfflineData.FirstOrDefault(x => x.CID == Player.CID);
    }

    internal static bool CanAutoLogin()
    {
        return CanAutoLoginFromTaskManager() && !P.TaskManager.IsBusy;
    }

    internal static bool CanAutoLoginFromTaskManager()
    {
        return !Svc.ClientState.IsLoggedIn
            && !Svc.Condition.Any()
            && IsTitleScreenReady();
    }

    internal static bool IsTitleScreenReady()
    {
        return TryGetAddonByName<AtkUnitBase>("_TitleMenu", out var title)
            && IsAddonReady(title)
            && title->UldManager.NodeListCount > 3
            && title->UldManager.NodeList[7]->IsVisible()
            && title->UldManager.NodeList[3]->Color.A == 0xFF
            && !TryGetAddonByName<AtkUnitBase>("TitleDCWorldMap", out _)
            && !TryGetAddonByName<AtkUnitBase>("TitleConnect", out _);
    }

    internal static OfflineCharacterData GetOfflineCharacterDataFromAdditionalRetainerDataKey(string key)
    {
        var cid = ulong.Parse(key.Split(" ")[0].Replace("#", ""), System.Globalization.NumberStyles.HexNumber);
        return C.OfflineData.FirstOrDefault(x => x.CID == cid);
    }

    internal static OfflineRetainerData GetOfflineRetainerDataFromAdditionalRetainerDataKey(string key)
    {
        return GetOfflineCharacterDataFromAdditionalRetainerDataKey(key).RetainerData.FirstOrDefault(x => x.Name == key.Split(" ")[1]);
    }

    internal static uint GetNextPlannedVenture(this AdditionalRetainerData data)
    {
        var index = data.GetNextPlannedVentureIndex();
        if(index == -1)
        {
            return 0;
        }
        else
        {
            return data.VenturePlan.ListUnwrapped[index];
        }
    }

    internal static int GetNextPlannedVentureIndex(this AdditionalRetainerData data)
    {
        if(data.VenturePlan.ListUnwrapped.Count == 0)
        {
            return -1;
        }
        else
        {
            if(data.VenturePlanIndex >= data.VenturePlan.ListUnwrapped.Count)
            {
                if(data.VenturePlan.PlanCompleteBehavior == PlanCompleteBehavior.Restart_plan)
                {
                    return 0;
                }
                else
                {
                    return -1;
                }
            }
            else
            {
                return (int)data.VenturePlanIndex;
            }
        }
    }

    internal static bool IsLastPlannedVenture(this AdditionalRetainerData data)
    {
        return data.VenturePlanIndex >= data.VenturePlan.ListUnwrapped.Count;
    }

    internal static bool IsVenturePlannerActive(this AdditionalRetainerData data)
    {
        return data.EnablePlanner && data.VenturePlan.ListUnwrapped.Count > 0;
    }

    internal static DateTime DateFromTimeStamp(uint timeStamp)
    {
        const long timeFromEpoch = 62135596800;
        return timeStamp == 0u
            ? DateTime.MinValue
            : new DateTime((timeStamp + timeFromEpoch) * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    internal static bool IsAnyRetainersCompletedVenture()
    {
        if(!ProperOnLogin.PlayerPresent)
        {
            return false;
        }

        if(C.OfflineData.TryGetFirst(x => x.CID == Svc.ClientState.LocalContentId, out var data))
        {
            var selectedRetainers = data.GetEnabledRetainers().Where(z => z.HasVentureOrReadyToAssign(data));
            return selectedRetainers.Any(z => z.GetVentureSecondsRemaining() <= 10);
        }
        return false;
    }

    internal static bool IsAllCurrentCharacterRetainersHaveMoreThan5Mins()
    {
        if(C.OfflineData.TryGetFirst(x => x.CID == Svc.ClientState.LocalContentId, out var data))
        {
            foreach(var z in data.GetEnabledRetainers())
            {
                if(z.GetVentureSecondsRemaining() < 5 * 60)
                {
                    return false;
                }
            }
        }
        return true;
    }

    internal static string GetActivePlayerInventoryName()
    {
        {
            if(TryGetAddonByName<AtkUnitBase>("InventoryLarge", out var addon) && addon->IsVisible)
            {
                return "InventoryLarge";
            }
        }
        {
            if(TryGetAddonByName<AtkUnitBase>("InventoryExpansion", out var addon) && addon->IsVisible)
            {
                return "InventoryExpansion";
            }
        }
        return "Inventory";
    }
    internal static (string Name, int EntrustDuplicatesIndex) GetActiveRetainerInventoryName()
    {
        if(TryGetAddonByName<AtkUnitBase>("InventoryRetainerLarge", out var addon) && addon->IsVisible)
        {
            return ("InventoryRetainerLarge", 8);
        }
        return ("InventoryRetainer", 5);
    }

    internal static IGameObject GetNearestRetainerBell(out float Distance)
    {
        var currentDistance = float.MaxValue;
        IGameObject currentObject = null;
        foreach(var x in Svc.Objects)
        {
            if(x.IsTargetable && (x.ObjectKind == ObjectKind.HousingEventObject || x.ObjectKind == ObjectKind.EventObj) && x.Name.ToString().EqualsIgnoreCaseAny(Lang.BellName))
            {
                var distance = Vector3.Distance(Svc.ClientState.LocalPlayer.Position, x.Position);
                if(distance < currentDistance)
                {
                    currentDistance = distance;
                    currentObject = x;
                }
            }
        }
        Distance = currentDistance;
        return currentObject;
    }

    internal static IGameObject GetReachableRetainerBell(bool extend)
    {
        if(Player.Object is null)
        {
            return null;
        }

        foreach(var x in Svc.Objects)
        {
            if((x.ObjectKind == ObjectKind.HousingEventObject || x.ObjectKind == ObjectKind.EventObj) && x.Name.ToString().EqualsIgnoreCaseAny(Lang.BellName))
            {
                var distance = extend && (VoyageUtils.Workshops.Contains(Svc.ClientState.TerritoryType) || Player.TerritoryIntendedUse == TerritoryIntendedUseEnum.Inn) ? 20f : GetValidInteractionDistance(x);
                if(Vector3.Distance(x.Position, Svc.ClientState.LocalPlayer.Position) < distance && x.IsTargetable)
                {
                    return x;
                }
            }
        }
        return null;
    }

    internal static bool AnyRetainersAvailableCurrentChara()
    {
        if(C.OfflineData.TryGetFirst(x => x.CID == Svc.ClientState.LocalContentId, out var data))
        {
            return data.GetEnabledRetainers().Any(z => z.GetVentureSecondsRemaining() <= C.UnsyncCompensation);
        }
        return false;
    }

    internal static AdditionalRetainerData GetAdditionalData(ulong cid, string name)
    {
        var key = GetAdditionalDataKey(cid, name, true);
        return C.AdditionalData[key];
    }

    internal static string GetAdditionalDataKey(ulong cid, string name, bool create = true)
    {
        var key = $"#{cid:X16} {name}";
        if(create && !C.AdditionalData.ContainsKey(key))
        {
            C.AdditionalData[key] = new();
        }
        return key;
    }

    public static string UpperCaseStr(ReadOnlySeString s, sbyte article = 0)
    {
        if(article == 1)
        {
            return s.ToDalamudString().ToString();
        }

        var sb = new StringBuilder(s.ToDalamudString().ToString());
        var lastSpace = true;
        for(var i = 0; i < sb.Length; ++i)
        {
            if(sb[i] == ' ')
            {
                lastSpace = true;
            }
            else if(lastSpace)
            {
                lastSpace = false;
                sb[i] = char.ToUpperInvariant(sb[i]);
            }
        }

        return sb.ToString();
    }

    internal static bool GenericThrottle => FrameThrottler.Throttle("AutoRetainerGenericThrottle", Utils.FrameDelay);
    internal static void RethrottleGeneric(int num)
    {
        FrameThrottler.Throttle("AutoRetainerGenericThrottle", num, true);
    }
    internal static void RethrottleGeneric()
    {
        FrameThrottler.Throttle("AutoRetainerGenericThrottle", Utils.FrameDelay, true);
    }

    internal static bool TrySelectSpecificEntry(string text, Func<bool> Throttler = null)
    {
        return TrySelectSpecificEntry(new string[] { text }, Throttler);
    }

    internal static bool TrySelectSpecificEntry(IEnumerable<string> text, Func<bool> Throttler = null)
    {
        return TrySelectSpecificEntry((x) => x.StartsWithAny(text), Throttler);
        /*if (TryGetAddonByName<AddonSelectString>("SelectString", out var addon) && IsAddonReady(&addon->AtkUnitBase))
        {
            var entry = GetEntries(addon).FirstOrDefault(x => x.EqualsAny(text));
            if (entry != null)
            {
                var index = GetEntries(addon).IndexOf(entry);
                if (index >= 0 && IsSelectItemEnabled(addon, index) && (Throttler?.Invoke() ?? GenericThrottle))
                {
                    ClickSelectString.Using((nint)addon).SelectItem((ushort)index);
                    DebugLog($"TrySelectSpecificEntry: selecting {entry}/{index} as requested by {text.Print()}");
                    return true;
                }
            }
        }
        else
        {
            RethrottleGeneric();
        }
        return false;*/
    }

    internal static bool TrySelectSpecificEntry(Func<string, bool> inputTextTest, Func<bool> Throttler = null)
    {
        if(TryGetAddonByName<AddonSelectString>("SelectString", out var addon) && IsAddonReady(&addon->AtkUnitBase))
        {
            InternalLog.Debug($"Entries: {new AddonMaster.SelectString(addon).Entries.Select(x => x.Text).Print("\n")}");
            if(new AddonMaster.SelectString(addon).Entries.TryGetFirst(x => inputTextTest(x.Text), out var entry))
            {
                InternalLog.Debug($"Entry found: {entry}");
                if(Throttler?.Invoke() ?? GenericThrottle)
                {
                    entry.Select();
                    InternalLog.Debug($"TrySelectSpecificEntry: selecting {entry}");
                    return true;
                }
            }
        }
        else
        {
            RethrottleGeneric();
        }
        return false;
    }

    internal static List<string> GetEntries(AddonSelectString* addon)
    {
        var list = new List<string>();
        for(var i = 0; i < addon->PopupMenu.PopupMenu.EntryCount; i++)
        {
            list.Add(MemoryHelper.ReadSeStringNullTerminated((nint)addon->PopupMenu.PopupMenu.EntryNames[i].Value).GetText());
        }
        return list;
    }

    internal static void TryNotify(string s)
    {
        if(DalamudReflector.TryGetDalamudPlugin("NotificationMaster", out var instance, true, true))
        {
            Safe(delegate
            {
                instance.GetType().Assembly.GetType("NotificationMaster.TrayIconManager", true).GetMethod("ShowToast").Invoke(null, new object[] { s, P.Name });
            }, true);
        }
    }

    public static int GenerateRandomDelay()
    {
        var roll = System.Random.Shared.NextSingle();

        if(roll < 0.6f)
        {
            return System.Random.Shared.Next(300, 350);
        }
        else if(roll < 0.9f)
        {
            return System.Random.Shared.Next(350, 400);
        }
        else
        {
            return System.Random.Shared.Next(400, 500);
        }
    }

    internal static float GetValidInteractionDistance(IGameObject bell)
    {
        if(bell.ObjectKind == ObjectKind.HousingEventObject)
        {
            return 6.5f;
        }
        else if(Inns.List.Contains((ushort)Svc.ClientState.TerritoryType))
        {
            return 4.75f;
        }
        else
        {
            return 4.6f;
        }
    }

    internal static float GetAngleTo(Vector2 pos)
    {
        return (MathHelper.GetRelativeAngle(Svc.ClientState.LocalPlayer.Position.ToVector2(), pos) + Svc.ClientState.LocalPlayer.Rotation.RadToDeg()) % 360;
    }

    internal static bool IsApartmentEntrance(this IGameObject obj)
    {
        return obj.Name.ToString().EqualsIgnoreCase(Lang.ApartmentEntrance);
    }

    internal static IGameObject GetNearestEntrance(out float Distance)
    {
        var currentDistance = float.MaxValue;
        IGameObject currentObject = null;

        foreach(var x in Svc.Objects)
        {
            if(x.IsTargetable && x.Name.ToString().EqualsIgnoreCaseAny([.. Lang.Entrance/*, Lang.ApartmentEntrance*/]))
            {
                var distance = Vector3.Distance(Svc.ClientState.LocalPlayer.Position, x.Position);
                if(distance < currentDistance)
                {
                    currentDistance = distance;
                    currentObject = x;
                }
            }
        }
        Distance = currentDistance;
        if(Distance > 20)
        {
            return null;
        }

        return currentObject;
    }

    internal static IGameObject GetEntranceAtLocation(Vector3 pos)
    {
        foreach(var x in Svc.Objects)
        {
            if(x.IsTargetable && x.Name.ToString().EqualsIgnoreCaseAny(Lang.Entrance))
            {
                var distance = Vector3.Distance(pos, x.Position);
                if(distance < 1f)
                {
                    return x;
                }
            }
        }
        return null;
    }

    internal static AtkUnitBase* GetSpecificYesno(Predicate<string> compare)
    {
        for(var i = 1; i < 100; i++)
        {
            try
            {
                var addon = (AtkUnitBase*)Svc.GameGui.GetAddonByName("SelectYesno", i).Address;
                if(addon == null)
                {
                    return null;
                }

                if(IsAddonReady(addon))
                {
                    var textNode = addon->GetTextNodeById(2);
                    if(textNode != null)
                    {
                        var text = GenericHelpers.ReadSeString(&textNode->NodeText).GetText();
                        if(compare(text))
                        {
                            PluginLog.Verbose($"SelectYesno {text} addon {i} by predicate");
                            return addon;
                        }
                    }
                }
            }
            catch(Exception e)
            {
                e.Log();
                return null;
            }
        }
        return null;
    }

    internal static AtkUnitBase* GetSpecificYesno(params string[] s)
    {
        for(var i = 1; i < 100; i++)
        {
            try
            {
                var addon = (AtkUnitBase*)Svc.GameGui.GetAddonByName("SelectYesno", i).Address;
                if(addon == null)
                {
                    return null;
                }

                if(IsAddonReady(addon))
                {
                    var textNode = addon->GetTextNodeById(2);
                    if(textNode != null)
                    {
                        var text = textNode->NodeText.GetText().Cleanup();
                        if(text.ContainsAny(s.Select(x => x.Cleanup())))
                        {
                            PluginLog.Verbose($"SelectYesno {s.Print()} addon {i}");
                            return addon;
                        }
                    }
                }
            }
            catch(Exception e)
            {
                e.Log();
                return null;
            }
        }
        return null;
    }

    internal static bool TryMatch(this string s, string pattern, out Match match)
    {
        var m = Regex.Match(s, pattern);
        if(m.Success)
        {
            match = m;
            return true;
        }
        else
        {
            match = null;
            return false;
        }
    }

    internal static bool IsCurrentRetainerEnabled()
    {
        return TryGetCurrentRetainer(out var ret) && C.SelectedRetainers.TryGetValue(Svc.ClientState.LocalContentId, out var rets) && rets.Contains(ret);
    }

    internal static bool TryGetCurrentRetainer(out string name)
    {
        if(Svc.Condition[ConditionFlag.OccupiedSummoningBell] && ProperOnLogin.PlayerPresent && Svc.Objects.Where(x => x.ObjectKind == ObjectKind.Retainer).OrderBy(x => Vector3.Distance(Svc.ClientState.LocalPlayer.Position, x.Position)).TryGetFirst(out var obj))
        {
            name = obj.Name.ToString();
            return true;
        }
        name = default;
        return false;
    }

    internal static uint GetVenturesAmount()
    {
        return (uint)InventoryManager.Instance()->GetInventoryItemCount(21072);
    }

    internal static bool IsInventoryFree()
    {
        return GetInventoryFreeSlotCount() >= C.MultiMinInventorySlots;
    }

    internal static void ResetEscIgnoreByWindows()
    {
        P.SubmarinePointPlanUI.RespectCloseHotkey = !C.IgnoreEsc;
        P.SubmarineUnlockPlanUI.RespectCloseHotkey = !C.IgnoreEsc;
        P.AutoRetainerWindow.RespectCloseHotkey = !C.IgnoreEsc;
        P.VenturePlanner.RespectCloseHotkey = !C.IgnoreEsc;
        P.VentureBrowser.RespectCloseHotkey = !C.IgnoreEsc;
        P.LogWindow.RespectCloseHotkey = !C.IgnoreEsc;
    }

    internal static string ToTimeString(long seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        var d = ":";
        return $"{t.Hours:D2}{d}{t.Minutes:D2}{d}{t.Seconds:D2}";
    }

    internal static string GetAddonText(uint num)
    {
        return Svc.Data.GetExcelSheet<Addon>().GetRow(num).Text.ToString();
    }

    internal static bool IsRetainerBell(this IGameObject o)
    {
        return o != null &&
            (o.ObjectKind == ObjectKind.EventObj || o.ObjectKind == ObjectKind.HousingEventObject)
            && o.Name.ToString().EqualsIgnoreCaseAny(Lang.BellName);
    }

    internal static long GetVentureSecondsRemaining(this GameRetainerManager.Retainer ret, bool allowNegative = true)
    {
        var x = ret.VentureCompleteTimeStamp - P.Time;
        return allowNegative ? x : Math.Max(0, x);
    }

    internal static long GetVentureSecondsRemaining(this OfflineRetainerData ret, bool allowNegative = true)
    {
        if(!ret.HasVenture)
        {
            return allowNegative ? -999 : Math.Max(0, -999);
        }

        var x = ret.VentureEndsAt - P.Time;
        return allowNegative ? x : Math.Max(0, x);
    }

    internal static bool TryGetRetainerByName(string name, out GameRetainerManager.Retainer retainer)
    {
        if(!GameRetainerManager.Ready)
        {
            retainer = default;
            return false;
        }
        for(var i = 0; i < GameRetainerManager.Count; i++)
        {
            var r = GameRetainerManager.Retainers[i];
            if(r.Name.ToString() == name)
            {
                retainer = r;
                return true;
            }
        }
        retainer = default;
        return false;
    }

    /// <summary>
    /// Default check in: Utils.PlayerInvetories
    /// </summary>
    /// <param name="types"></param>
    /// <returns></returns>
    internal static int GetInventoryFreeSlotCount(InventoryType[] types = null)
    {
        types ??= PlayerInvetories;
        var c = InventoryManager.Instance();
        var slots = 0;
        foreach(var x in types)
        {
            var inv = c->GetInventoryContainer(x);
            for(var i = 0; i < inv->Size; i++)
            {
                if(inv->Items[i].ItemId == 0)
                {
                    slots++;
                }
            }
        }
        return slots;
    }

    internal static bool TryParseRetainerName(string s, out string retainer)
    {
        retainer = default;
        if(!GameRetainerManager.Ready)
        {
            return false;
        }
        for(var i = 0; i < GameRetainerManager.Count; i++)
        {
            var r = GameRetainerManager.Retainers[i];
            var rname = r.Name.ToString();
            if(s.Contains(rname) && (retainer == null || rname.Length > retainer.Length))
            {
                retainer = rname;
            }
        }
        return retainer != default;
    }

    private static bool PopupContains(string source, string name)
    {
        if(Svc.Data.Language == ClientLanguage.Japanese)
        {
            return source.Contains($"（{name}）");
        }
        else if(Svc.Data.Language == ClientLanguage.French)
        {
            return source.Contains($"Menu de {name}");
        }
        else if(Svc.Data.Language == ClientLanguage.German)
        {
            return source.Contains($"Du hast {name}");
        }
        else
        {
            return source.Contains($"Retainer: {name}");
        }
    }

    internal static IGameObject GetNearestWorkshopEntrance(out float Distance)
    {
        Utils.ExtraLog($"GetNearestWorkshopEntrance: Begin");
        var currentDistance = float.MaxValue;
        IGameObject currentObject = null;
        foreach(var x in Svc.Objects)
        {
            Utils.ExtraLog($"GetNearestWorkshopEntrance: Scanning object table: object={x}, targetable={x.IsTargetable}");
            if(x.IsTargetable && x.Name.ToString().EqualsIgnoreCaseAny(Lang.AdditionalChambersEntrance))
            {
                var distance = Vector3.Distance(Svc.ClientState.LocalPlayer.Position, x.Position);
                Utils.ExtraLog($"GetNearestWorkshopEntrance: check passed, object={x}, targetable={x.IsTargetable}, distance={distance}");
                if(distance < currentDistance)
                {
                    Utils.ExtraLog($"GetNearestWorkshopEntrance: distance is less than current {currentDistance}, assigning from {currentObject}, object={x}, targetable={x.IsTargetable}, distance={distance}");
                    currentDistance = distance;
                    currentObject = x;
                }
            }
        }
        Distance = currentDistance;
        Utils.ExtraLog($"GetNearestWorkshopEntrance: End with distance={currentDistance}, obj={currentObject}");
        return currentObject;
    }
}
