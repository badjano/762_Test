using DistrictControl.Fight;

namespace DistrictControl.Presentation
{
    public interface IShotPresentation
    {
        bool Enabled { get; set; }
        void Present(in ShotEvent shot);
    }
}
