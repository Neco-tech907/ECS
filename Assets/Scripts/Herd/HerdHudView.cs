using UnityEngine;

namespace Esc.Herd
{
    // СЦЕНАРИЙ 2 на стороне GameObject (UI).
    // Висит на обычном объекте HerdHud в SampleScene (не в подсцене).
    // Читает уже готовые посчитанные числа из синглтона HerdHudData (никаких циклов по овцам в MonoBehaviour).
    public class HerdHudView : MonoBehaviour
    {
        private const string StatusText = "Flow Field обходит препятствия. Удерживайте E — овцы пойдут за пастухом.";

        private void OnGUI()
        {
            const int pad = 16;
            GUIStyle box = new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(12, 12, 12, 12)
            };
            GUIStyle label = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15
            };

            GUI.Box(new Rect(pad, pad, 560, 185), GUIContent.none, box);
            GUI.Label(new Rect(pad + 12, pad + 8, 536, 169), BuildHudText(), label);
        }

        private string BuildHudText()
        {
            // Сценарий 2: HUD просто забирает готовый синглтон HerdHudData через EntityManager (TryGetSingleton).
            // Тяжёлый поиск ближайшей среди всех овец уже выполнила Burst-система HerdHudGatherSystem.
            if (!EntityWorldAccess.TryGetSingleton(out HerdHudData hud))
                return "HUD: мир Entity ещё не готов.\n" + StatusText;

            string nearest = hud.HasNearest
                ? $"Ближайшая овца: HP {hud.NearestHealth:0}  stamina {hud.NearestStamina:0.0}  dist {hud.NearestDistance:0.0} м"
                : "Ближайшая овца: нет живых";

            string goalTarget = hud.FlowFieldTargetIsShepherd ? "Пастух (E)" : "Загон (Pen)";
            string flowLine = $"Flow Field: цель ({hud.FlowFieldGoalCell.x}, {hud.FlowFieldGoalCell.y}) [{goalTarget}]  преград: {hud.FlowFieldBlockedCells} кл.";
            string fsmLine = $"Состояния FSM: В загон: {hud.GoToPenCount} | За пастухом: {hud.FollowShepherdCount} | Отдых: {hud.RestCount}";

            return $"Живых овец: {hud.AliveCount}\n{fsmLine}\n{flowLine}\n{nearest}\n{StatusText}";
        }
    }
}
