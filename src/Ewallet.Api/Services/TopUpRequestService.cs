using Ewallet.Api.DTOs;
using Ewallet.Api.Models;
using Ewallet.Api.Repositories;

namespace Ewallet.Api.Services;

public sealed class TopUpRequestService : ITopUpRequestServices
{
    private readonly ITopUpRequest _repository;

    public TopUpRequestService(ITopUpRequest repository, ITransactionRepository repoTransaction, IWalletRepository repoWallet)
    {
        _repository = repository;
    }

    public async Task<TopUpResponse?> ConfirmTopUpAsync(long id, CancellationToken cancellationToken)
    {
        if(id <= 0)
        {
            throw new InvalidOperationException("ID tidak valid");
        }
        var confrim = await _repository.ConfirmAsync(id, cancellationToken);
        if (!confrim)
        {
            throw new ArgumentException("Gagal Konfirmasi");
        }

        var findTopUpConfirm = await _repository.GetByIdTopUp(id, cancellationToken);
        if(findTopUpConfirm is null)
        {
            throw new ArgumentNullException("Data topUp konfirmasi tidak ditemukan");
        }

        return new TopUpResponse(
            findTopUpConfirm.Id,
            findTopUpConfirm.TransactionId,
            findTopUpConfirm.WalletId,
            new PaymentMethodResponse(
                findTopUpConfirm.PaymentMethods.Id,
                findTopUpConfirm.PaymentMethods.Code,
                findTopUpConfirm.PaymentMethods.Name
            ),
            findTopUpConfirm.Amount,
            findTopUpConfirm.Status,
            findTopUpConfirm.CreatedAtUtc,
            findTopUpConfirm.ExpiresAtUtc
        );
    }

    public async Task<TopUpResponse?> GetByWalletIdTopUpAsync(long walletId, CancellationToken cancellationToken)
    {
        if(walletId <= 0)
        {
            throw new ArgumentException("Id tidak valid");
        }

        var topUp = await _repository.GetByWalledIdTopUp(walletId,cancellationToken);
        if(topUp is null)
        {
            return null;
        }

        return new TopUpResponse(
            topUp.Id,
            topUp.TransactionId,
            topUp.WalletId,
            new PaymentMethodResponse(
                topUp.PaymentMethods.Id,
                topUp.PaymentMethods.Code,
                topUp.PaymentMethods.Name
            ),
            topUp.Amount,
            topUp.Status,
            topUp.CreatedAtUtc,
            topUp.ExpiresAtUtc
        );
    }
}