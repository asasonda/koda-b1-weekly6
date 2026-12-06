using System.Xml.Schema;
using Ewallet.Api.Data;
using Ewallet.Api.DTOs;
using Ewallet.Api.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Ewallet.Api.Repositories;

public sealed class EfTopUpRequestRespository : ITopUpRequest
{
    private readonly AppDbContext _db;
    
    public EfTopUpRequestRespository(AppDbContext db)
    {
        _db = db;
    }

    public async Task<TopUpRequests?> GetByIdTopUp(long id, CancellationToken cancellationToken)
    {
        return await _db.TopUpRequests.AsNoTracking().Include(tp => tp.PaymentMethods).FirstOrDefaultAsync(tp => tp.Id == id, cancellationToken);
    }

    public async Task<TopUpRequests?> GetByWalledIdTopUp(long walletId, CancellationToken cancellationToken)
    {
        return await _db.TopUpRequests.AsNoTracking().Include(tp => tp.PaymentMethods).FirstOrDefaultAsync(tp => tp.WalletId == walletId, cancellationToken);
    }

    public async Task<bool> ConfirmAsync(long id, CancellationToken cancellationToken)
    {
        await using var transactions = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var topUp = await _db.TopUpRequests.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
            if(topUp is null || topUp.Status != "PENDING")
            {
                return false;
            }
            if(topUp.ExpiresAtUtc >= DateTimeOffset.UtcNow)
            {
                topUp.Expired();
                await _db.SaveChangesAsync(cancellationToken);
                await transactions.CommitAsync(cancellationToken);
                return false;
            }

            var transaction = await _db.Transactions.FirstOrDefaultAsync(t => t.Id == topUp.TransactionId, cancellationToken);
            if(transaction is null || transaction.Status != "PENDING")
            {
                return false;
            }

            var wallet = await _db.Wallets.FirstOrDefaultAsync(w => w.Id == topUp.WalletId, cancellationToken);
            if(wallet is null)
            {
                return false;
            }

            var balanceBefore = wallet.Balance;
            wallet.AddBalance(topUp.Amount);
            var balanceAfter = wallet.Balance;
            
            topUp.ConfirmationSuccess();
            transaction.ConfirmationSuccess();

            var walletMutation = new WalletMutations(
                transaction.Id,
                wallet.Id,
                "IN",
                topUp.Amount,
                balanceBefore,
                balanceAfter
            );

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == wallet.UsersId, cancellationToken);
            if(user is null)
            {
                return false;
            }

            var auditLog = new AuditLogs(
                user.Id,
                transaction.Id,
                "Confimation TopUp",
                "TopUpRequests",
                topUp.Id.ToString(),
                transaction.Status,
                "Topup successfuly",
                null
            );

            _db.WalletMutations.Add(walletMutation);
            _db.AuditLogs.Add(auditLog);
            await _db.SaveChangesAsync(cancellationToken);
            await transactions.CommitAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException) 
        {
            await transactions.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await transactions.RollbackAsync(cancellationToken);
            throw;
        }
        catch
        {
            await transactions.RollbackAsync(cancellationToken);
            throw;
        }
    }
}