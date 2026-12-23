using System;

namespace WeldKit.Domain.WelderCert.Models
{
    public class WeldingQualification
    {
        public int Id { get; set; }
        public int WelderId { get; set; }
        /// <summary>操作类型：手工焊焊工 / 焊机操作工（含机动焊、自动焊）</summary>
        public string OperatorType { get; set; }
        public string WelderName { get; set; }
        public string ProjectCode { get; set; }
        public string WeldMethod { get; set; }
        public string MaterialCategory { get; set; }
        public string TestPiecePosition { get; set; }
        public string Backing { get; set; }
        public string WeldMetalThickness { get; set; }
        public string OuterDiameter { get; set; }
        public string FillerMetalCategory { get; set; }
        public string WeldingProcessFactor { get; set; }
        public string StackType { get; set; }       // 耐蚀堆焊NS/耐磨堆焊NM
        public string StackThickness { get; set; }   // 堆焊母材厚度
        public DateTime? ExamDate { get; set; }
        public DateTime? CertIssueDate { get; set; }
        public DateTime? CertExpireDate { get; set; }
        public string ExamResult { get; set; }
        public string ExamInstitution { get; set; }
        public string CertificateNo { get; set; }
        public string Remark { get; set; }
        /// <summary>建档时间：由数据库默认值填充（不在模型里取当前时间，保持模型可重放）。</summary>
        public DateTime CreateTime { get; set; }
    }
}
