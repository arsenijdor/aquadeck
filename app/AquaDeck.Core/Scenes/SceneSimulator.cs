using AquaDeck.Core.Drawing;

namespace AquaDeck.Core.Scenes;

/// <summary>
/// Сцена: картинку рахує код, а не набір кадрів. Кожен виклик <see cref="Draw"/> малює
/// один кадр у момент <paramref name="seconds"/>, а <paramref name="dt"/> — скільки минуло
/// з попереднього кадра. Рух виходить безперервним і ніколи не зациклюється — так само,
/// як на самій платі.
/// </summary>
public abstract class SceneSimulator
{
    /// <summary>Ідентифікатор сцени: той самий, що розуміє прошивка в POST /api/scene.</summary>
    public abstract string Id { get; }

    public abstract void Draw(MonoCanvas canvas, float seconds, float dt);

    /// <summary>Сцена за ідентифікатором або null, якщо про таку не знаємо.</summary>
    public static SceneSimulator? Create(string id) => id switch
    {
        "aquarium" => new AquariumSim(),
        "bounce" => new BounceSim(),
        _ => null,
    };
}
