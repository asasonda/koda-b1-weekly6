using Ewallet.Api.DTOs;
using Ewallet.Api.Models;

namespace Ewallet.Api.Repositories;

public interface ITopUpRequest
{
    Task<TopUpRequests?> GetByWalledIdTopUp(long walletId, CancellationToken cancellationToken);
    Task<TopUpRequests?> GetByIdTopUp(long id, CancellationToken cancellationToken);
    // Task<bool> ConfirmAsync(WalletMutations walletMutations, AuditLogs auditLogs, CancellationToken cancellationToken);
    Task<bool> ConfirmAsync(long id, CancellationToken cancellationToken);
}