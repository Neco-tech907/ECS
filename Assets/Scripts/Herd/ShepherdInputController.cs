using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Esc.Herd
{
    // СЦЕНАРИЙ 1 (GameObject -> Entity): ввод игрока-пастуха.
    // Висит на обычном GameObject PlayerArmature в SampleScene.
    // Почему направление GameObject -> Entity: ввод (Input System) и позиция пастуха рождаются в MonoBehaviour.
    // Если бы ECS-система сама читала Keyboard.current, она потеряла бы Burst и Jobs.
    // Поэтому MonoBehaviour сам собирает чистую структуру ShepherdInput и кладёт её в синглтон ECS.
    public class ShepherdInputController : MonoBehaviour
    {
        private void Update()
        {
            // Читаем клавишу E из нового Input System.
            Keyboard keyboard = Keyboard.current;
            bool followHeld = keyboard != null && keyboard.eKey.isPressed;

            // Передаём чистые неуправляемые данные (позицию пастуха и флаг E) в синглтон мира Entity через EntityManager.
            EntityWorldAccess.TrySetSingleton(new ShepherdInput
            {
                Position = (float3)transform.position,
                FollowHeld = followHeld
            });
        }
    }
}
