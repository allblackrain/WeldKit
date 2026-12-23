using System.Collections.Generic;
using System.Data;
using WeldKit.Application.Abstractions.Wpq;
using WeldKit.Domain.Wpq.Models;

namespace WeldKit.Infrastructure.Sqlite.Wpq
{
    public class WeldingMethodRepository : WpqRepositoryBase, IWpqWeldingMethodRepository
    {
        /// <summary>焊接评定数据仓储（独立库 WeldKit_Wpq.db）。</summary>
        public WeldingMethodRepository(WpqDbFactory factory) : base(factory) { }

        public DataTable GetAll()
        {
            return ExecuteQuery("SELECT * FROM welding_methods WHERE is_active=1 ORDER BY id");
        }

        public WeldingMethod GetById(int id)
        {
            var dt = ExecuteQuery("SELECT * FROM welding_methods WHERE id=@id",
                new Dictionary<string, object> { { "@id", id } });
            if (dt.Rows.Count == 0) return null;
            var row = dt.Rows[0];
            return new WeldingMethod
            {
                Id = (int)(long)row["id"],
                Name = GetString(row["name"]),
                Abbreviation = GetString(row["abbreviation"]),
                Description = GetString(row["description"]),
                ApplicableToButtWeld = GetBool(row["applicable_to_butt_weld"]),
                ApplicableToFilletWeld = GetBool(row["applicable_to_fillet_weld"]),
                ApplicableToSurfacing = GetBool(row["applicable_to_surfacing"]),
                ApplicableToStudWeld = GetBool(row["applicable_to_stud_weld"]),
                IsActive = GetBool(row["is_active"])
            };
        }

        public int Insert(WeldingMethod wm)
        {
            string sql = @"INSERT INTO welding_methods (name, abbreviation, description, applicable_to_butt_weld,
                          applicable_to_fillet_weld, applicable_to_surfacing, applicable_to_stud_weld)
                          VALUES (@name, @abbr, @desc, @butt, @fillet, @surf, @stud);
                          SELECT last_insert_rowid();";
            var result = ExecuteScalar(sql, new Dictionary<string, object>
            {
                { "@name", wm.Name },
                { "@abbr", wm.Abbreviation },
                { "@desc", wm.Description },
                { "@butt", wm.ApplicableToButtWeld ? 1 : 0 },
                { "@fillet", wm.ApplicableToFilletWeld ? 1 : 0 },
                { "@surf", wm.ApplicableToSurfacing ? 1 : 0 },
                { "@stud", wm.ApplicableToStudWeld ? 1 : 0 }
            });
            return System.Convert.ToInt32(result);
        }

        public void Update(WeldingMethod wm)
        {
            string sql = @"UPDATE welding_methods SET name=@name, abbreviation=@abbr, description=@desc,
                          applicable_to_butt_weld=@butt, applicable_to_fillet_weld=@fillet,
                          applicable_to_surfacing=@surf, applicable_to_stud_weld=@stud WHERE id=@id";
            ExecuteNonQuery(sql, new Dictionary<string, object>
            {
                { "@id", wm.Id },
                { "@name", wm.Name },
                { "@abbr", wm.Abbreviation },
                { "@desc", wm.Description },
                { "@butt", wm.ApplicableToButtWeld ? 1 : 0 },
                { "@fillet", wm.ApplicableToFilletWeld ? 1 : 0 },
                { "@surf", wm.ApplicableToSurfacing ? 1 : 0 },
                { "@stud", wm.ApplicableToStudWeld ? 1 : 0 }
            });
        }
    }
}
