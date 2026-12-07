using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CurtainCall.UI.SceneIntegration.Tests
{
    public sealed partial class DevStartLauncherPlayTests
    {
        [UnityTest, Category("SpaceRoleHud"), Category("FixedPerformerRegression")]
        public IEnumerator LobbyHud_RealSessionReadyAndStartPreservePosition()
        {
            yield return SceneManager.LoadSceneAsync("Start",LoadSceneMode.Single);
            yield return MenuReady();
            var session=Find("CurtainCall.Network.Session.NetworkSessionManager");
            var host=(System.Threading.Tasks.Task<bool>)Call(session,"HostLanAsync",(ushort)17793);
            while(!host.IsCompleted)yield return null;
            Assert.IsTrue(host.Result);
            Assert.IsTrue((bool)Call(Find("CurtainCall.StartLobby.StartLobbyFlow"),"OpenLobbyAsHost"));
            float until=Time.realtimeSinceStartup+30;
            while((!SceneManager.GetSceneByName("Lobby").isLoaded || (bool)Static("CurtainCall.UI.SceneIntegration.SceneCurtainTransition","IsActive")) && Time.realtimeSinceStartup<until)yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            var binding=Find("CurtainCall.UI.SceneIntegration.LobbyHudBinding");Assert.IsNotNull(binding);
            Assert.That(Get(VisibleRole("Objective"),"Title"),Is.EqualTo("출연 명단 서명"));
            var info=Field(binding,"info");
            Assert.AreEqual(false,Get(info,"IsCodeVisible"));
            Call(info,"ToggleCodeVisibility");Assert.AreEqual(true,Get(info,"IsCodeVisible"));
            string oldClipboard=GUIUtility.systemCopyBuffer;
            try{Call(info,"RequestCopy");Assert.AreEqual(Get(session,"JoinKey"),GUIUtility.systemCopyBuffer);}
            finally{GUIUtility.systemCopyBuffer=oldClipboard;}
            var board=Field(binding,"board");Call(board,"Use");yield return null;
            Assert.AreEqual(true,Get(board,"LocalReady"));
            var room=Field(binding,"room");room.GetType().GetField("introSeconds").SetValue(room,30f);
            var player=(Component)Static("CurtainCall.Network.PlayerSync.NetworkPlayer","Local");
            Assert.IsNotNull(player);
            var catalog=T("CurtainCall.CharacterArt.PlayerAppearanceCatalog");
            var choice=catalog.GetMethod("DefaultFor").Invoke(Resources.Load("Settings/PlayerAppearanceCatalog"),new object[]{0});
            int defaultOutfit=(int)choice.GetType().GetField("outfit").GetValue(choice);
            Assert.AreEqual(defaultOutfit,Get(player,"AppearanceOutfit"));
            Assert.AreEqual(choice.GetType().GetField("model").GetValue(choice),Get(player,"AppearanceModel"));
            Assert.IsNull(GameObject.Find("Outfit"),"기본 단원은 의상과 탈을 한 세트로 사용한다.");
            Call(player,"RequestAppearance",0,defaultOutfit);
            float outfitDeadline=Time.realtimeSinceStartup+5;
            while (!GameObject.Find("Outfit") && Time.realtimeSinceStartup<outfitDeadline) yield return null;
            var select=GameObject.Find("Outfit");Assert.IsNotNull(select,"기존 캐릭터의 의상 선택");
            select.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            Assert.AreEqual((defaultOutfit+1)%4,Get(player,"AppearanceOutfit"),"로비에서 선택한 의상은 호스트가 확정한다.");
            var free=(int)catalog.GetMethod("FindAvailableOutfit").Invoke(null,new object[]{1,4,new[]{1}});
            Assert.AreEqual(2,free,"다음 참가자의 기본 의상이 이미 사용 중이면 남은 의상을 배정한다.");
            var lever=(Component)Field(binding,"lever");
            var target=lever.transform.position+Vector3.right*.5f;target.y=player.transform.position.y;
            Call(player.GetComponent(T("CurtainCall.Player.PlayerMover")),"SetStartPose",target,Quaternion.identity);
            yield return new WaitForSecondsRealtime(.1f);
            var before=player.transform.position;
            Call(lever,"Use");
            yield return new WaitForSecondsRealtime(.5f);
            Assert.AreEqual("Playing",Get(session,"GameState").ToString());
            Assert.That(Get(VisibleRole("SystemEvent"),"Title"),Is.EqualTo("막이 오릅니다"));
            Assert.IsNull(VisibleRole("Objective"));
            var delta=player.transform.position-before;delta.y=0;
            Assert.Less(delta.magnitude,.25f,"Starting the intro must not send the host back to lobby spawn.");
            Assert.IsNull(GameObject.Find("Room Info"));
            Assert.IsTrue(((Component)info).gameObject.activeInHierarchy);
        }
    }
}
