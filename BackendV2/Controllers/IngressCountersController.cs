using BackendV2.Auth;
using BackendV2.Gateway;
using BackendV2.Gateway.Ingress;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BackendV2.Controllers;

public sealed record IngressCountersView(string Mode, IReadOnlyDictionary<string, long> Counters);

/// <summary>
/// Bộ đếm kết cục của cửa vào Phần 1 (nhận, lặp, lệch phiên bản, thiếu khoá, Node chưa duyệt, gói lạ...) cho trang sức khoẻ,
/// để bản tin bị bỏ luôn nhìn thấy được. Chỉ có số liệu khi <c>Contract:Mode = V1</c>.
/// </summary>
[ApiController]
[Route("api/gateway/ingress-counters")]
[Authorize(Policy = Policies.DeviceManagement)]
public class IngressCountersController : ControllerBase
{
    private readonly IngressCounters _counters;
    private readonly ContractOptions _contract;

    public IngressCountersController(IngressCounters counters, IOptions<ContractOptions> contract)
    {
        _counters = counters;
        _contract = contract.Value;
    }

    [HttpGet]
    public ActionResult<IngressCountersView> Get() => Ok(new IngressCountersView(_contract.Mode.ToString(), _counters.Snapshot()));
}
