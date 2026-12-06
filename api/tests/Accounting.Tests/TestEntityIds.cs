namespace Accounting.Tests;

/// <summary>
/// Asigna el <c>Id</c> y un <c>PublicId</c> únicos que en producción pone la base, para que los fakes puedan
/// distinguir entidades por sus identificadores.
/// </summary>
internal static class TestEntityIds
{
    public static T WithIds<T>(this T entity, long id) where T : class
    {
        typeof(T).GetProperty("Id")!.SetValue(entity, id);
        typeof(T).GetProperty("PublicId")?.SetValue(entity, Guid.NewGuid());
        return entity;
    }
}
