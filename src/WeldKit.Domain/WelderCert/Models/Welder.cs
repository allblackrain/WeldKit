using System;

namespace WeldKit.Domain.WelderCert.Models
{
    public class Welder
    {
        public int Id { get; set; }
        public string EmployeeNo { get; set; }
        public string Name { get; set; }
        public string Gender { get; set; }
        public string IdCard { get; set; }
        public string Phone { get; set; }
        public string Company { get; set; }
        public string Department { get; set; }
        public DateTime? BirthDate { get; set; }
        public DateTime? HireDate { get; set; }
        public string CertificateNo { get; set; }
        public DateTime? CertIssueDate { get; set; }
        public DateTime? CertExpireDate { get; set; }
        public string Status { get; set; } = "在职";
        public string Remark { get; set; }
        /// <summary>
        /// 建档时间。**不在模型里取当前时间**（2026-10-23）：落库时由数据库默认值
        /// （<c>datetime('now','localtime')</c>）填充，读回时来自库；模型保持可重放。
        /// </summary>
        public DateTime CreateTime { get; set; }
    }
}
