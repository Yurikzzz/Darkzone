using UnityEngine;
using System;

public class Enemy : MonoBehaviour, IDamageable
{
    [Header("Stats")]
    [SerializeField] private float maxHealth = 50f;

    [Header("Death")]
    [SerializeField] private float deathDestroyDelay = 1f;

    private float currentHealth;
    private bool isDead;

    public event Action<float, float> OnHealthChanged;
    public event Action OnDeath;

    public float CurrentHealth => currentHealth;
    public float MaxHealth => maxHealth;
    public bool IsAlive => !isDead && currentHealth > 0f;

    protected virtual void Awake()
    {
        currentHealth = maxHealth;
    }

    protected virtual void Start()
    {
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    public void TakeDamage(float damage)
    {
        if (!IsAlive) return;

        currentHealth -= damage;
        currentHealth = Mathf.Max(0f, currentHealth);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);

        if (currentHealth <= 0f)
            Die();
    }

    public void Heal(float amount)
    {
        if (!IsAlive) return;

        currentHealth += amount;
        currentHealth = Mathf.Min(currentHealth, maxHealth);
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    /// <summary>
    /// Scales the enemy's max and current health by the given zone multiplier.
    /// </summary>
    public void ApplyHealthMultiplier(float multiplier)
    {
        float mult = Mathf.Max(0.1f, multiplier);
        maxHealth = Mathf.Max(1f, maxHealth * mult);
        currentHealth = maxHealth;
        OnHealthChanged?.Invoke(currentHealth, maxHealth);
    }

    protected virtual void Die()
    {
        if (isDead) return;
        isDead = true;

        OnDeath?.Invoke();

        if (GetComponent<EnemyLootDropper>() == null)
        {
            int count = UnityEngine.Random.Range(1, 3);
            float baseAngle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            for (int i = 0; i < count; i++)
            {
                float angle = baseAngle + i * (Mathf.PI * 2f / count) + UnityEngine.Random.Range(-0.3f, 0.3f);
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                CoinPickup.Spawn(transform.position, 1, dir * UnityEngine.Random.Range(1.8f, 2.8f));
            }
        }

        DisableCombatAndPhysicsOnDeath();

        float destroyDelay = 0f;
        if (TryGetComponent<EnemyAnimation>(out var enemyAnim))
        {
            destroyDelay = enemyAnim.GetDeathDuration(deathDestroyDelay);
        }
        else if (TryGetComponent<Animator>(out var anim) && anim.runtimeAnimatorController != null)
        {
            destroyDelay = deathDestroyDelay;
        }

        if (destroyDelay > 0f)
            Destroy(gameObject, destroyDelay);
        else
            Destroy(gameObject);
    }

    private void DisableCombatAndPhysicsOnDeath()
    {
        if (TryGetComponent<EnemyAttack>(out var enemyAttack))
        {
            enemyAttack.CancelAttack();
            enemyAttack.enabled = false;
        }

        if (TryGetComponent<EnemyMovement>(out var enemyMovement))
        {
            enemyMovement.enabled = false;
        }

        if (TryGetComponent<Rigidbody2D>(out var rb))
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = false;
        }

        Collider2D[] colliders = GetComponentsInChildren<Collider2D>();
        foreach (Collider2D col in colliders)
        {
            if (col != null)
                col.enabled = false;
        }
    }
}

