namespace WeldKit.Domain.WelderCert.Models
{
    public class TestProjectCode
    {
        public string WeldMethod { get; set; }
        public string MaterialCategory { get; set; }
        public string TestPiecePosition { get; set; }
        public bool HasBacking { get; set; }
        public string WeldMetalThickness { get; set; }
        public string OuterDiameter { get; set; }
        public string FillerMetalCategory { get; set; }
        public string WeldingProcessFactor { get; set; }
        public string OperatorType { get; set; } // 手工焊/机动焊/自动焊
        public string StackType { get; set; } // 耐蚀堆焊NS/耐磨堆焊NM
        public string StackThickness { get; set; }
    }
}
