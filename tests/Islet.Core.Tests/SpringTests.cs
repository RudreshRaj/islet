using Islet.Core.Island;

namespace Islet.Core.Tests;

public class SpringTests
{
    [Fact]
    public void Settles_on_target()
    {
        var spring = new Spring(0f) { Target = 100f };

        for (var i = 0; i < 600 && spring.Step(1f / 60f); i++) { }

        Assert.True(spring.IsSettled);
        Assert.Equal(100f, spring.Value);
    }

    [Fact]
    public void Settled_spring_does_not_move()
    {
        var spring = new Spring(5f);

        Assert.False(spring.Step(1f / 60f));
        Assert.Equal(5f, spring.Value);
    }

    [Fact]
    public void Large_time_step_stays_stable()
    {
        var spring = new Spring(0f) { Target = 1f };

        spring.Step(0.5f);

        Assert.InRange(spring.Value, 0f, 1.5f);
    }
}
