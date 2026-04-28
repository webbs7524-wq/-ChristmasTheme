using System.Collections.Generic;
using UnityEngine;

namespace Chrismas_theme.Theme;

internal sealed class SnowflakeCollisionEffectRelay : MonoBehaviour
{
    private readonly List<ParticleCollisionEvent> collisionEvents = new();
    private ParticleSystem? sourceParticles;

    internal void Initialize(ParticleSystem particleSystem)
    {
        sourceParticles = particleSystem;
    }

    private void OnParticleCollision(GameObject other)
    {
        if (sourceParticles == null || ChristmasThemeManager.Instance == null)
            return;

        var collisionEventCount = sourceParticles.GetCollisionEvents(other, collisionEvents);
        if (collisionEventCount <= 0)
            return;

        ChristmasThemeManager.Instance.EmitSnowCollisionEffects(collisionEvents, collisionEventCount);
    }
}
