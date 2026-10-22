namespace NtRadar.Domain.Common;

// Base de todas as entidades: Id Guid gerado no próprio domínio
// Guid v7 (ordenado por tempo) evita fragmentação dos índices no PostgreSQL
public abstract class Entity
{
    protected Entity()
    {
        Id = Guid.CreateVersion7();
    }

    public Guid Id { get; private set; }
}
