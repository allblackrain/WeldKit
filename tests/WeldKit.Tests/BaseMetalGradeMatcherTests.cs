using System.Data;
using WeldKit.Application.Wpq;
using Xunit;

namespace WeldKit.Tests
{
    /// <summary>
    /// 母材牌号匹配（<see cref="BaseMetalGradeMatcher"/>）：锻件等级后缀剥离 + 唯一性判断。
    ///
    /// <para>背景：车间牌号常写 16MnIII（16Mn 的 III 级锻件），而母材库只建到牌号本体 16Mn。
    /// 原来评定查询/焊接数据推荐只做精确/前缀/包含匹配，原样查不到就报「母材中找不到该材质」。</para>
    /// </summary>
    public class BaseMetalGradeMatcherTests
    {
        private static DataTable BuildTable(params string[] grades)
        {
            var dt = new DataTable();
            dt.Columns.Add("id", typeof(int));
            dt.Columns.Add("grade", typeof(string));
            dt.Columns.Add("category_code", typeof(string));
            dt.Columns.Add("group_code", typeof(string));
            for (int i = 0; i < grades.Length; i++)
            {
                dt.Rows.Add(i + 1, grades[i], "Fe-1", "Fe-1-2");
            }
            return dt;
        }

        /// <summary>带 uns 列的快照（与 <c>MaterialRepository.GetAllBaseMetals</c> 的投影一致）。</summary>
        private static DataTable BuildTableWithUns(params string[] gradeUnsPairs)
        {
            var dt = new DataTable();
            dt.Columns.Add("id", typeof(int));
            dt.Columns.Add("grade", typeof(string));
            dt.Columns.Add("uns", typeof(string));
            dt.Columns.Add("category_code", typeof(string));
            dt.Columns.Add("group_code", typeof(string));
            for (int i = 0; i < gradeUnsPairs.Length; i += 2)
            {
                dt.Rows.Add(i / 2 + 1, gradeUnsPairs[i], gradeUnsPairs[i + 1], "Fe-8", "Fe-8-1");
            }
            return dt;
        }

        private static string Hit(DataTable t, string grade)
        {
            var row = BaseMetalGradeMatcher.Find(t, grade);
            return row == null ? null : row["grade"].ToString();
        }

        [Fact]
        public void StripForgingGrade_只剥三四二一级后缀_不动牌号本体()
        {
            // 后缀带等级才能截短
            foreach (var g in new[] { "16MnI", "16MnII", "16MnIII", "16MnIV", "S30408III" })
            {
                Assert.Equal(g.StartsWith("S") ? "S30408" : "16Mn", BaseMetalGradeMatcher.StripForgingGrade(g));
            }

            // Q345R / 304L / 16MnD / 16MnDR 本身就是牌号（R/D/L 不是等级后缀），截短就全错了
            foreach (var g in new[] { "Q345R", "304L", "16MnDR", "16MnD" })
            {
                Assert.Equal(g, BaseMetalGradeMatcher.StripForgingGrade(g));
            }
        }

        [Fact]
        public void Find_带等级后缀按本体命中_但精确行不被抢走()
        {
            var t = BuildTable("16Mn", "16MnD", "16MnDR");

            Assert.Equal("16Mn", Hit(t, "16MnIII"));
            // 16MnD / 16MnDR 是库里独立的两行，精确命中优先于截短
            Assert.Equal("16MnD", Hit(t, "16MnD"));
            Assert.Equal("16MnDR", Hit(t, "16MnDR"));
        }

        [Fact]
        public void Find_大小写空格不敏感_查不到与多义都返回null()
        {
            var only16Mn = BuildTable("16Mn");
            Assert.Equal("16Mn", Hit(only16Mn, " 16mniii "));
            Assert.Null(Hit(only16Mn, "S30408III"));      // 剥完后缀库里也没有

            // 「唯一性」是原有口径：前缀命中两条以上不猜，避免安到错牌号上
            Assert.Null(Hit(BuildTable("16Mn", "16MnD"), "16M"));
        }

        /// <summary>
        /// 不锈钢常按统一数字代号填写（S30408 = 06Cr19Ni10），它只存在 uns 列。
        /// 只比 grade 的话，评定查询输入 S30408 一律报「未找到该牌号」。
        /// </summary>
        [Fact]
        public void Find_按UNS命中_但牌号列优先且多义不猜()
        {
            var t = BuildTableWithUns("06Cr19Ni10", "S30408", "022Cr17Ni12Mo2", "S31603");

            Assert.Equal("06Cr19Ni10", Hit(t, "S30408"));
            Assert.Equal("022Cr17Ni12Mo2", Hit(t, "S31603"));
            Assert.Equal("06Cr19Ni10", Hit(t, " s30408 "));     // 大小写、前后空格都不敏感
            Assert.Equal("06Cr19Ni10", Hit(t, "S30408III"));    // 带锻件等级：先剥后缀再匹配

            // 真有一行 grade 就叫 S30408 时，牌号精确优先，不被 uns 抢走
            var both = BuildTableWithUns("06Cr19Ni10", "S30408", "S30408", "");
            Assert.Equal("S30408", BaseMetalGradeMatcher.Find(both, "S30408")["grade"].ToString());

            // UNS 前缀命中多条同样不猜
            Assert.Null(Hit(BuildTableWithUns("06Cr19Ni10", "S30408", "022Cr19Ni10", "S30403"), "S3040"));

            // 快照没有 uns 列（手工表 / 别的投影）时保持原样，不抛异常
            var noUns = BuildTable("06Cr19Ni10");
            Assert.Equal("06Cr19Ni10", Hit(noUns, "06Cr19Ni10"));
            Assert.Null(Hit(noUns, "S30408"));
        }
    }
}
