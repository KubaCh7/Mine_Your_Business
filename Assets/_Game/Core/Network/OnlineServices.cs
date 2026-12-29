using System;
using System.IO;
using System.Threading.Tasks;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The way out of the local network: Unity's services. A player is signed in without a name or a password, a host
    // gets a place on a relay server and a short code for it, the others find that place with the code.
    // Nothing here runs until somebody asks for an internet game or for voice, so a local game needs no internet.
    public static class OnlineServices
    {
        public const string NoService = "Could not reach the online service";
        public const string NoGame = "No game with this code";

        private const float Patience = 20f;   // seconds before a step counts as failed

        private static Task signing;
        private static FileStream seat;

        public static bool SignedIn =>
            UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            signing = null;
            seat?.Dispose();
            seat = null;
        }

        // Safe to call as often as needed: everybody who asks at the same time waits for the same sign-in.
        // Throws when it does not work.
        public static async Task SignIn()
        {
            if (SignedIn) return;
            if (signing == null || signing.IsCompleted) signing = SignInOnce();
            await InTime(signing);
        }

        private static async Task SignInOnce()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync(new InitializationOptions().SetProfile(Profile()));
            var who = AuthenticationService.Instance;
            if (who.IsSignedIn) return;
            try
            {
                await who.SignInAnonymouslyAsync();
            }
            catch (AuthenticationException) when (who.SessionTokenExists)
            {
                // The saved player is no longer known (deleted, or too old). A new one is as good.
                who.ClearSessionToken();
                await who.SignInAnonymouslyAsync();
            }
        }

        // Two windows on one computer have to be two players, or the second one throws the first one out of the voice
        // channel. Each window holds one file open; the first file that is free says who this window is.
        private static string Profile()
        {
            for (int i = 0; i < 8; i++)
                try
                {
                    seat = new FileStream(Path.Combine(Application.persistentDataPath, "player" + i + ".lock"),
                        FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                    return "player" + i;
                }
                catch (IOException)
                {
                    // Another window sits there.
                }
                catch (UnauthorizedAccessException)
                {
                    break;
                }
            return "player" + Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        // A place on a relay server for this host, and the code that leads the others to it.
        // The host has to start within a few seconds, or the server gives the place away.
        public static async Task<(RelayServerData line, string code)> OpenLine(int guests)
        {
            await SignIn();
            var place = await InTime(RelayService.Instance.CreateAllocationAsync(guests));
            string code = await InTime(RelayService.Instance.GetJoinCodeAsync(place.AllocationId));
            return (place.ToRelayServerData("dtls"), code);
        }

        public static async Task<RelayServerData> FindLine(string code)
        {
            await SignIn();
            var place = await InTime(RelayService.Instance.JoinAllocationAsync(code));
            return place.ToRelayServerData("dtls");
        }

        // What the menu says about it. The technical reason goes to the log.
        public static string Explain(Exception error)
        {
            Debug.LogWarning("Online service: " + error.GetType().Name + ": " + error.Message);
            return error is RelayServiceException
            {
                Reason: RelayExceptionReason.JoinCodeNotFound or RelayExceptionReason.EntityNotFound or
                    RelayExceptionReason.AllocationNotFound or RelayExceptionReason.InvalidRequest or
                    RelayExceptionReason.InvalidArgument
            } ? NoGame : NoService;
        }

        public static async Task InTime(Task work)
        {
            if (await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(Patience))) != work)
            {
                // Nobody waits for it any more. Its error, if one comes, must not surface later on its own.
                _ = work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                throw new TimeoutException("no answer in " + Patience + " s");
            }
            await work;
        }

        private static async Task<T> InTime<T>(Task<T> work)
        {
            await InTime((Task)work);
            return work.Result;
        }
    }
}
