using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SampleJokaso.Core.Entities;
using SampleJokaso.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SampleJokaso.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class JokasoController : ControllerBase
    {
        private readonly JokasoDbContext _context;

        public JokasoController(JokasoDbContext context)
        {
            _context = context;
        }

        // 1. 物件一覧を取得（元請けやキーワードで絞り込み可能）
        [HttpGet]
        public async Task<ActionResult<IEnumerable<JokasoMaster>>> GetAll([FromQuery] ContractorType? contractor, [FromQuery] string? search)
        {
            var query = _context.JokasoMasters.AsQueryable();

            if (contractor.HasValue)
                query = query.Where(j => j.Contractor == contractor.Value);

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(j => j.ClientName.Contains(search) || j.Area.Contains(search) || j.Address.Contains(search));

            return await query.ToListAsync();
        }

        // 2. ID指定で1件取得
        [HttpGet("{id}")]
        public async Task<ActionResult<JokasoMaster>> GetById(int id)
        {
            var item = await _context.JokasoMasters
                .Include(j => j.Inspections)
                .Include(j => j.BlowerMaintenances)
                .FirstOrDefaultAsync(j => j.Id == id);

            if (item == null) return NotFound("指定された物件が見つかりません。");
            return item;
        }

        // 3. 新規物件登録（現地確認待ちの仮登録にも使用）
        [HttpPost]
        public async Task<ActionResult<JokasoMaster>> Create(JokasoMaster master)
        {
            _context.JokasoMasters.Add(master);
            await _context.SaveChangesAsync();
            return CreatedAtAction(nameof(GetById), new { id = master.Id }, master);
        }
    }
}