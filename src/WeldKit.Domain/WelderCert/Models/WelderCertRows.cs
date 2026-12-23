using System.Collections.Generic;

namespace WeldKit.Domain.WelderCert.Models
{
    /// <summary>类别行（类别代号 + 名称）。源自原项目 DatabaseService.CategoryRow。</summary>
    public class CategoryRow
    {
        public string Code { get; set; }
        public string Name { get; set; }
    }

    /// <summary>母材牌号行（对应表 MaterialGrades）。源自原项目 DatabaseService.MaterialGradeRow。</summary>
    public class MaterialGradeRow
    {
        public string CategoryCode { get; set; }
        public string CategoryName { get; set; }
        public string Grade { get; set; }
        public string UnifiedNumber { get; set; }
    }

    /// <summary>填充金属牌号行（对应表 FillerMetalGrades）。源自原项目 DatabaseService.FillerGradeRow。</summary>
    public class FillerGradeRow
    {
        public string CategoryCode { get; set; }
        public string CategoryName { get; set; }
        public string Model { get; set; }
        public string Grade { get; set; }
    }
}
