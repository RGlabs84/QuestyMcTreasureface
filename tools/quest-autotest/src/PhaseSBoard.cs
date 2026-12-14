// review-board-placed (2026-12-14): the notice board as it stands in the world, a three-quarter view at midday, taken in phase S right after shot 05 with the same light and
// the same board. For the lead's art page (the owner's look at the baked board in the game's own light), NOT for the store: it is not in screenshots\shots.json and is written
// with the other review frames by Shot() into the run's images folder (review-board-menu is phase B's, B7).
using System.Collections;
using QuestMod.Quests.Server;
using UnityEngine;

namespace QuestAutoTest
{
    public partial class AutoTest
    {
        IEnumerator SsBoardPlaced(SsState st, GameObject board, Vector3 site, Vector3 fwd)
        {
            Player p = Player.m_localPlayer;
            if (board == null || p == null) { Result("FAIL", "S-board review-board-placed: the board as placed, three-quarter, midday", "no board or no player"); yield break; }
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            // the face looks back along -fwd at the player; the three-quarter view stands 40 degrees off that line, 5 m from the board, the camera close behind the eye
            float a = 40f * Mathf.Deg2Rad;
            Vector3 stand = site - fwd * (5f * Mathf.Cos(a)) + right * (5f * Mathf.Sin(a));
            Vector3 middle = board.transform.position + Vector3.up * 1.3f;
            SsHideMe(st, true);
            SsStand(stand, middle, 4f);
            if (GameCamera.instance != null) { if (!st.CamSet) { st.WasDistance = GameCamera.instance.m_distance; st.CamSet = true; } GameCamera.instance.m_distance = 1.0f; }
            yield return Sec(0.8f);
            yield return TgAim(middle, 6);
            yield return Sec(1.2f);
            Rect r = SsSignScreen(board);
            bool onScreen = r.width > 0f && r.xMin >= 0f && r.xMax <= Screen.width && r.yMin >= 0f && r.yMax <= Screen.height && r.height >= 0.3f * Screen.height;
            EnvMan e = EnvMan.instance;
            bool midday = e != null && e.m_debugTimeOfDay && Mathf.Abs(e.m_debugTime - 0.5f) < 0.01f;
            yield return Shot("review-board-placed", false);
            Check(onScreen && midday && board.GetComponent<NoticeBoard>() != null && NoticeBoardPrefab.Built == "art",
                "S-board review-board-placed: the notice board as placed, a three-quarter view (40 degrees off its face), at midday, wholly on the screen (for the lead's art page, not the store)",
                $"the board is {r.width:0} x {r.height:0} px at {r.xMin:0},{r.yMin:0} of {Screen.width} x {Screen.height} (wholly inside and at least 30 per cent of the height: {onScreen}); midday {midday}; built from {NoticeBoardPrefab.Built}; the HUD hidden for the frame");
        }
    }
}
