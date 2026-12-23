
namespace JwCore
{
    public interface IHasCreateFrom
    {
        public CreateFromType CreateFrom { get; set; }
    }

    public enum CreateFromType
    {
        Analysis = 0,
        ManuallyAdd= 1,
    }
}
