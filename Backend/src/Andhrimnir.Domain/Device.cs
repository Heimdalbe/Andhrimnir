namespace Andhrimnir.Domain;

public sealed class Device
{
    public int Id { get; private set; }
    public required string Name { get; set; }
    public int Count { get; set; }
    public int PlacesPerDevice { get; set; }
    public bool IsActive { get; set; } = true;
}
