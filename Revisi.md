# Revisi Project E-Wallet – Weekly 6

## Revisi Weekly 6

| No. | Revisi | Status |
|---|---|---|
| 1 | Menambahkan Pagination | Selesai |
| 2 | Memperbaiki alur Service ke Repository (tidak langsung ke Model) | Selesai |
| 3 | Menangani Concurrency | Selesai |
| 4 | RowVersion | Selesai |



## 1. Pagination

Menambahkan fitur pagination pada endpoint yang menampilkan data dalam jumlah banyak, seperti:
- Transaction History
- Wallet Mutation History

Base URL: http://localhost:5256

### 1. Transaction History

**Pagination**
```http
GET http://localhost:5256/api/wallets/1/history/transactions?page=1&pageSize=5
Accept: application/json
```
![Pagination](Screenshot/pagination/1.png)

**Filter berdasarkan Reference Number**
```http
GET http://localhost:5256/api/wallets/1/history/transactions?referenceNo=RF001
Accept: application/json
```
![Pagination](Screenshot/pagination/2.png)

**Filter berdasarkan Type dan Status**
```http
GET http://localhost:5256/api/wallets/1/history/transactions?type=TRANSFER&status=SUCCESS
Accept: application/json
```
![Pagination](Screenshot/pagination/3.png)

**Filter tanggal dan Sorting**
```http
GET http://localhost:5256/api/wallets/1/history/transactions?fromDate=2026-12-01&toDate=2026-12-17&sort=date_desc&page=1&pageSize=10
Accept: application/json
```
![Pagination](Screenshot/pagination/4.png)

### 2. Wallet Mutation History

**Pagination**
```http
GET http://localhost:5256/api/wallets/1/history/mutations?page=1&pageSize=10
Accept: application/json
```
![Pagination](Screenshot/pagination/5.png)

**Filter Mutasi IN**
```http
GET http://localhost:5256/api/wallets/1/history/mutations?direction=IN
Accept: application/json
```
![Pagination](Screenshot/pagination/6.png)

**Filter Mutasi OUT**
```http
GET http://localhost:5256/api/wallets/1/history/mutations?direction=OUT
Accept: application/json
```
![Pagination](Screenshot/pagination/7.png)

**Filter Reference Number dan Tanggal**
```http
GET http://localhost:5256/api/wallets/1/history/mutations?referenceNo=RF001&fromDate=2026-11-01&toDate=2026-12-17&sort=date_desc
Accept: application/json
```
![Pagination](Screenshot/pagination/8.png)


## 2. Alur Service ke Repository

Memperbaiki alur komunikasi antara layer Service dan Repository.

Pada confirm TopUPRepository memangil method pada model, sedangkan pada service sebagai logic/prosesnya, jadi TIDAK mengambil MODEL di dalam SERVICE
```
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
```

### Pada Service hanya return response untuk ditampilkan
```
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
```



## 3. Concurrency

Menerapkan concurrency handling untuk mencegah inkonsistensi data ketika beberapa proses mengakses atau mengubah data secara bersamaan.

### pada wallet sudah ditangani Concurrency control dengan row version untuk memastikan tidak ada dua pengguna yang saling menimpa perubahan data pada baris (row) yang sama secara bersamaan 
Ketika EF Core mendeteksi RowVersion berbeda dengan versi yang sebelumnya dibaca, EF akan melempar DbUpdateConcurrencyException


### Pada Create TopUp
```
public async Task<bool> CreateTopUp(Transactions transactions, TopUpRequests topUpRequests, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            _db.Transactions.Add(transactions);
            _db.TopUpRequests.Add(topUpRequests);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException) 
        {
            await transaction.RollbackAsync(cancellationToken);
            _db.Entry(transactions).State = EntityState.Detached;
            _db.Entry(topUpRequests).State = EntityState.Detached;
            throw;
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await transaction.RollbackAsync(cancellationToken);
            _db.Entry(transactions).State = EntityState.Detached;
            _db.Entry(topUpRequests).State = EntityState.Detached;
            throw;
        }
        catch (System.Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            _db.Entry(transactions).State = EntityState.Detached;
            _db.Entry(topUpRequests).State = EntityState.Detached;
            throw;
        }
    }
```

### Pada Confirm TopUp
```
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
```

### Transfer
```
public async Task<bool> TransferAsync(Transactions transactions, WalletMutations senderMutation, WalletMutations receiverMutation, AuditLogs auditLogs, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            _db.Transactions.Add(transactions);
            await _db.SaveChangesAsync(cancellationToken);
            _db.WalletMutations.Add(senderMutation);
            _db.WalletMutations.Add(receiverMutation);
            _db.AuditLogs.Add(auditLogs);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException) 
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
```


## RowVersion
Rowversion ditambahkan pada field wallet agar memastikan tidak ada dua pengguna yang saling menimpa perubahan data pada baris (row) yang sama secara bersamaan

### pada field wallet
```
public byte[] RowVersion {get; private set;} = null!;
```

### pada dbcontex
```
entity.Property(w => w.RowVersion)
    .IsRequired()
    .IsRowVersion();
```

### pada tabel hasil rowversion

![RowVersion](Screenshot/rowversion.png)
---