// Copyright © Erickson Lopez. MIT License.
using System.Threading.Tasks;

namespace EricksonLopez.Events.Showcase;

/// <summary>
/// Defines a self-contained executable showcase level in the progressive curriculum.
/// </summary>
public interface ILevel
{
    /// <summary>Gets the zero-based curriculum level number.</summary>
    int LevelNumber { get; }

    /// <summary>Gets the descriptive title of this showcase level.</summary>
    string Title { get; }

    /// <summary>Executes the level demonstrations and runtime invariant assertions.</summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous level execution.</returns>
    Task RunAsync();
}
