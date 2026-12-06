using Ewallet.Api.DTOs;

namespace Ewallet.Api.Services;

public interface IWalletServices
{
    Task<WalletResponse?> GetByIdWalletAsync(long id, CancellationToken cancellationToken);
    Task<TransactionsTopUp?> TopUpAsync(long id, TopUpRequest request, CancellationToken cancellationToken);

    // Task<TransactionResponse?> TransferAsync(TransferRequest request, CancellationToken cancellationToken);
}