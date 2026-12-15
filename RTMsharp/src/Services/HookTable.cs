using System.Collections.Generic;

namespace RTMsharp.Services;

/// <summary>One native function AOSharp hooks inside the Anarchy Online client.</summary>
public readonly record struct HookSpec(string Module, string Symbol, string Event);

/// <summary>
/// The real hook table AOSharp installs, read from AOSharp.Bootstrap.Main.SetupHooks
/// (evidence ev_7cde06b6…). The bootstrap resolves each native export by its MSVC-decorated symbol
/// name (not a hardcoded address) and routes it to a managed delegate — which is why it survives
/// client patches better than offset-based hooks. RTMsharp will reinstall exactly this set when the
/// injection engine lands; for now the table drives the readiness report and the roadmap.
/// </summary>
public static class HookTable
{
    public static readonly IReadOnlyList<HookSpec> Hooks = new List<HookSpec>
    {
        new("Gamecode.dll",        "?RunEngine@n3EngineClientAnarchy_t@@UAEXM@Z",                    "game loop / per-frame update"),
        new("Gamecode.dll",        "?N3Msg_CastNanoSpell@n3EngineClientAnarchy_t@@QAEXABVIdentity_t@@0@Z", "cast nano/spell"),
        new("Gamecode.dll",        "?N3Msg_PerformSpecialAction@n3EngineClientAnarchy_t@@QAE_NABVIdentity_t@@@Z", "perform special action"),
        new("Gamecode.dll",        "?PlayfieldInit@n3EngineClientAnarchy_t@@UAEXI@Z",                "playfield init"),
        new("Gamecode.dll",        "?N3Msg_SendInPlayMessage@n3EngineClientAnarchy_t@@QBE_NXZ",      "send in-play message"),
        new("N3.dll",              "?AddChildDynel@n3Playfield_t@@QAEXPAVn3Dynel_t@@ABVVector3_t@@ABVQuaternion_t@@@Z", "dynel (entity) spawn"),
        new("GUI.dll",             "?TeleportStartedMessage@FlowControlModule_t@@CAXXZ",             "teleport started"),
        new("Gamecode.dll",        "?TeleportFailed@TeleportTrier_t@@QAEXXZ",                        "teleport failed"),
        new("GUI.dll",             "?ModuleActivated@OptionPanelModule_c@@UAEX_N@Z",                 "option panel activated"),
        new("GUI.dll",             "?ViewDeleted@WindowController_c@@QAEXPAVView@@@Z",               "view deleted"),
        new("GUI.dll",             "?RemoveWindow@WindowController_c@@QAEXPAVWindow@@@Z",             "window removed"),
        new("MessageProtocol.dll", "?DataBlockToMessage@@YAPAVMessage_t@@IPAX@Z",                    "decode incoming packet"),
        new("GUI.dll",             "?SlotJoinTeamRequest@TeamViewModule_c@@AAEXABVIdentity_t@@ABV?$basic_string@DU?$char_traits@D@std@@V?$allocator@D@2@@std@@@Z", "team join request"),
        new("GUI.dll",             "?SlotJoinTeamRequestFailedTooLow@TeamViewModule_c@@AAEXABVIdentity_t@@@Z",  "team join failed (too low)"),
        new("GUI.dll",             "?SlotJoinTeamRequestFailedTooHigh@TeamViewModule_c@@AAEXABVIdentity_t@@@Z", "team join failed (too high)"),
        new("GUI.dll",             "?HandleGroupMessage@ChatGUIModule_c@@AAEXPBUGroupMessage_t@Client_c@ppj@@@Z", "group chat message"),
        new("GUI.dll",             "?SlotContainerOpened@InventoryGUIModule_c@@AAEXABVIdentity_t@@_N1@Z", "container opened"),
        new("GUI.dll",             "?SetValue@ButtonBase_c@@UAEXABVVariant@@_N@Z",                   "button set value"),
        new("GUI.dll",             "?SlotButtonToggled@CheckBox_c@@AAEX_N@Z",                        "checkbox toggled"),
        new("GUI.dll",             "?Select@MultiListViewItem_c@@QAEX_N0@Z",                         "list item selected"),
        new("AFCM.dll",            "?GetID@DynamicID_t@@QAEHPBD_N@Z",                                "resolve dynamic id"),
        new("Connection.dll",      "?Send@Connection_t@@QAEHIIPBX@Z",                                "network send"),
        new("ws2_32.dll",          "recv",                                                          "raw socket recv"),
    };
}
