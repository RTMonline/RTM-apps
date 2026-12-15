using System;
using System.Linq;
using AOSharp.Common.GameData;
using AOSharp.Core;
using AOSharp.Core.IPC;
using AOSharp.Core.UI;
using TravelPlugin.IPCMessages;

namespace TravelPlugin
{
    /// <summary>
    /// 2.6: Ctrl+T team toggle and automatic team invite acceptance.
    ///
    /// Ctrl+T on a character that is in a team: every injected character leaves its team (team off).
    /// Ctrl+T on a character that is not in a team: that character becomes the leader and every other
    /// injected character asks it for an invite (TeamJoinRequestMessage); the leader invites each one
    /// (AO# Team.Invite) and the invites are accepted automatically (Team.TeamRequest -> e.Accept()).
    /// A character still outside the team asks again every few seconds until a deadline.
    /// Pattern taken from aosp-bots Automaton.Inf (ToggleTeam / LocalTeamMessageReceived / OnTeamRequest).
    ///
    /// Invites from anyone else (buffers, warpers) are accepted when "Accept team invites" is ticked on
    /// that character. Invites from the leader of a running Ctrl+T team-up are always accepted.
    /// Ctrl+T ignores "Join in": it is not a travel key.
    /// </summary>
    public partial class Travel
    {
        public const string TeamKeyName = "Ctrl+T";
        private const int VK_T = 0x54;
        private const int TeamRow = -3;
        private bool _teamKeyWasDown;

        private const double JoinRetryInterval = 4.0;   // ask the leader again after this many seconds
        private const double JoinTimeout = 20.0;        // give up joining after this
        private const double LeaveFirstDelay = 1.5;     // after leaving another team, wait before asking

        private class TeamJoin
        {
            public Identity Leader;
            public int PressId;
            public double NextRequest;
            public double Deadline;
        }

        private TeamJoin _join;

        private void StartTeam()
        {
            _ipc.RegisterCallback((int)TravelOpcode.TeamCommand, OnTeamCommandReceived);
            _ipc.RegisterCallback((int)TravelOpcode.TeamJoinRequest, OnTeamJoinRequestReceived);
            Team.TeamRequest += OnTeamRequest;
        }

        private void StopTeam()
        {
            Team.TeamRequest -= OnTeamRequest;
        }

        private void PollTeamKey(bool active, bool ctrl)
        {
            bool down = active && IsDown(VK_T);
            bool pressed = down && !_teamKeyWasDown;
            _teamKeyWasDown = down;
            if (pressed && ctrl && Time.NormalTime - _lastPressTime >= PressCooldown)
            {
                _lastPressTime = Time.NormalTime;
                ToggleTeamEverywhere();
            }
        }

        /// <summary>Ctrl+T pressed here: team off if this character is in a team, otherwise team up with this one as leader.</summary>
        private void ToggleTeamEverywhere()
        {
            int pressId = _random.Next(1, int.MaxValue);
            Identity me = DynelManager.LocalPlayer.Identity;

            if (Team.IsInTeam)
            {
                StartPress(pressId, $"{TeamKeyName} pressed on {MyName}: team off on all characters");
                _ipc.Broadcast(new TeamCommandMessage { PressId = pressId, Action = (int)TeamAction.Off, Leader = Identity.None });
                LeaveTeam(pressId);
            }
            else
            {
                _join = null;
                StartPress(pressId, $"{TeamKeyName} pressed on {MyName}: team up, {MyName} leads");
                _ipc.Broadcast(new TeamCommandMessage { PressId = pressId, Action = (int)TeamAction.Up, Leader = me });
                Report(TeamRow, pressId, false, true, "leader - inviting the other characters");
            }
        }

        private void OnTeamCommandReceived(int senderId, IPCMessage message)
        {
            var msg = (TeamCommandMessage)message;

            if ((TeamAction)msg.Action == TeamAction.Off)
            {
                StartPress(msg.PressId, $"{TeamKeyName} pressed on {NameOf(senderId)}: team off on all characters");
                _join = null;
                LeaveTeam(msg.PressId);
                return;
            }

            StartPress(msg.PressId, $"{TeamKeyName} pressed on {NameOf(senderId)}: team up, {NameOf(senderId)} leads");

            if (Team.IsInTeam && Team.Members.Any(m => m.Identity == msg.Leader))
            {
                _join = null;
                Report(TeamRow, msg.PressId, false, true, "already in the leader's team");
                return;
            }

            double now = Time.NormalTime;
            _join = new TeamJoin { Leader = msg.Leader, PressId = msg.PressId, NextRequest = now, Deadline = now + JoinTimeout };

            if (Team.IsInTeam)
            {
                // In someone else's team (for example a buffer's): leave it first, then ask.
                SafeTeamCall(() => Team.Leave(), "leave team");
                _join.NextRequest = now + LeaveFirstDelay;
                Report(TeamRow, msg.PressId, false, true, "left the other team, joining the leader");
            }
        }

        private void LeaveTeam(int pressId)
        {
            if (!Team.IsInTeam)
            {
                Report(TeamRow, pressId, false, true, "not in a team");
                return;
            }

            bool leader = SafeIsLeader();
            bool ok = SafeTeamCall(() => { if (leader) Team.Disband(); else Team.Leave(); }, leader ? "disband" : "leave team");
            Report(TeamRow, pressId, false, ok, ok ? (leader ? "team disbanded" : "left the team") : "could not leave the team");
        }

        /// <summary>Runs every frame: keep asking the leader for an invite until in its team or out of time.</summary>
        private void PollTeamJoin()
        {
            TeamJoin join = _join;
            if (join == null)
                return;

            double now = Time.NormalTime;

            if (Team.IsInTeam && Team.Members.Any(m => m.Identity == join.Leader))
            {
                _join = null;
                Report(TeamRow, join.PressId, false, true, "joined the team");
                return;
            }

            if (now >= join.Deadline)
            {
                _join = null;
                Report(TeamRow, join.PressId, false, false, $"no invite within {JoinTimeout:0} s - not teamed (too far away, or team full?)");
                return;
            }

            if (now < join.NextRequest || Game.IsZoning || Team.IsInTeam)
                return;

            join.NextRequest = now + JoinRetryInterval;
            _ipc.Broadcast(new TeamJoinRequestMessage { Character = DynelManager.LocalPlayer.Identity, Leader = join.Leader });
        }

        /// <summary>The leader receives "invite me" and invites that character.</summary>
        private void OnTeamJoinRequestReceived(int senderId, IPCMessage message)
        {
            var msg = (TeamJoinRequestMessage)message;
            LocalPlayer me = DynelManager.LocalPlayer;
            if (me == null || msg.Leader != me.Identity)
                return;

            if (Team.IsInTeam && Team.Members.Any(m => m.Identity == msg.Character))
                return;

            SafeTeamCall(() => Team.Invite(msg.Character), "invite");
        }

        /// <summary>Any team invite to this character.</summary>
        private void OnTeamRequest(object sender, TeamRequestEventArgs e)
        {
            try
            {
                if (Game.IsZoning)
                    return; // same as Automaton.Inf: no answer while zoning

                bool fromOwnLeader = _join != null && e.Requester == _join.Leader;
                if (!fromOwnLeader && !_settings.AcceptTeamInvites)
                    return; // leave it to the player

                e.Accept();
                if (!fromOwnLeader)
                    Chat.WriteLine($"[Travel] Accepted team invite from {NameOfIdentity(e.Requester)}.", ChatColor.LightBlue);
            }
            catch (Exception ex)
            {
                Chat.WriteLine($"[Travel] Could not accept team invite: {ex.Message}", ChatColor.Red);
            }
        }

        private static bool SafeTeamCall(Action call, string what)
        {
            try
            {
                call();
                return true;
            }
            catch (Exception e)
            {
                Chat.WriteLine($"[Travel] Team {what} failed: {e.Message}", ChatColor.Red);
                return false;
            }
        }

        private static bool SafeIsLeader()
        {
            try { return Team.IsLeader; } catch { return false; }
        }

        private static string NameOfIdentity(Identity id)
        {
            try
            {
                SimpleChar player = DynelManager.Players.FirstOrDefault(p => p.Identity == id);
                if (player != null)
                    return player.Name;
            }
            catch { }
            return "another player";
        }
    }
}
