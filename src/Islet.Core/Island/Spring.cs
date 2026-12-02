namespace Islet.Core.Island;

public struct Spring(float value, float stiffness = 420f, float damping = 34f)
{
    private const float MaxStep = 1f / 240f;
    private const float Epsilon = 0.01f;

    public float Value = value;
    public float Velocity;
    public float Target = value;
    public float Stiffness = stiffness;
    public float Damping = damping;

    public readonly bool IsSettled => Velocity == 0f && Value == Target;

    public void Snap(float value)
    {
        Value = Target = value;
        Velocity = 0f;
    }

    public bool Step(float dt)
    {
        if (IsSettled)
            return false;

        while (dt > 0f)
        {
            var h = MathF.Min(dt, MaxStep);
            var accel = Stiffness * (Target - Value) - Damping * Velocity;
            Velocity += accel * h;
            Value += Velocity * h;
            dt -= h;
        }

        if (MathF.Abs(Velocity) < Epsilon * 10f && MathF.Abs(Target - Value) < Epsilon)
        {
            Value = Target;
            Velocity = 0f;
        }

        return !IsSettled;
    }
}
