using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ConsultorioFinanceiro.Api.Dados;

/// <summary>
/// Banco de todas as contas. Cada registro de <see cref="IDaUsuaria"/> é de uma conta só: as consultas trazem apenas os
/// da conta atual (sem conta, nenhum), o registro novo recebe a conta atual, e as chaves compostas com a conta impedem
/// ligar uma sessão, cobrança ou pagamento a um registro de outra conta, mesmo por um id adivinhado.
/// </summary>
public sealed class FinanceiroDbContext(DbContextOptions<FinanceiroDbContext> options, ContaAtual? conta = null) : DbContext(options)
{
    /// <summary>Lido a cada consulta pelo filtro. Zero não existe: sem conta, nada aparece.</summary>
    private int UsuariaIdAtual => conta?.UsuariaId ?? 0;

    public DbSet<Usuaria> Usuarias => Set<Usuaria>();
    public DbSet<Passkey> Passkeys => Set<Passkey>();
    public DbSet<EventoDeSeguranca> EventosDeSeguranca => Set<EventoDeSeguranca>();
    public DbSet<Paciente> Pacientes => Set<Paciente>();
    public DbSet<Sessao> Sessoes => Set<Sessao>();
    public DbSet<Cobranca> Cobrancas => Set<Cobranca>();
    public DbSet<Avaliacao> Avaliacoes => Set<Avaliacao>();
    public DbSet<Recebimento> Recebimentos => Set<Recebimento>();
    public DbSet<Alocacao> Alocacoes => Set<Alocacao>();
    public DbSet<Convenio> Convenios => Set<Convenio>();
    public DbSet<TipoDoConvenio> TiposDeConvenio => Set<TipoDoConvenio>();
    public DbSet<RegraDeValor> Regras => Set<RegraDeValor>();

    protected override void ConfigureConventions(ModelConfigurationBuilder convencoes)
    {
        // por extenso no banco: mudar a ordem dos enums não muda o significado dos registros
        convencoes.Properties<Modalidade>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<SituacaoDaSessao>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<SituacaoDaGuia>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<FormaDePagamento>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<Periodicidade>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Usuaria>(e =>
        {
            // NOCASE: "Ana" e "ana" são o mesmo usuário
            e.Property(u => u.Usuario).HasMaxLength(50).UseCollation("NOCASE");
            e.HasIndex(u => u.Usuario).IsUnique();
            e.Property(u => u.SenhaHash).HasMaxLength(200);
            e.Property(u => u.Selo).HasMaxLength(64);
            e.Property(u => u.IdWebAuthn).HasMaxLength(64);
            e.HasIndex(u => u.IdWebAuthn).IsUnique();
        });

        model.Entity<Passkey>(e =>
        {
            e.ToTable("Passkeys");
            e.Property(p => p.Nome).HasMaxLength(RegrasDePasskey.TamanhoDoNome);
            e.Property(p => p.IdDaCredencial).HasMaxLength(1023);
            e.HasIndex(p => p.IdDaCredencial).IsUnique();
            e.Property(p => p.Transportes).HasMaxLength(100);
            e.HasOne(p => p.Usuaria).WithMany(u => u.Passkeys).HasForeignKey(p => p.UsuariaId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<EventoDeSeguranca>(e =>
        {
            e.ToTable("EventosDeSeguranca");
            e.HasIndex(x => x.Sequencia).IsUnique();
            e.HasIndex(x => x.HashAnterior).IsUnique(); // a corrente não pode ter bifurcação
            e.Property(x => x.Tipo).HasMaxLength(40);
            e.Property(x => x.Ip).HasMaxLength(45);
            e.Property(x => x.Detalhe).HasMaxLength(100);
            e.Property(x => x.HashAnterior).HasMaxLength(64);
            e.Property(x => x.Hash).HasMaxLength(64);
        });

        model.Entity<Paciente>(e =>
        {
            DaUsuaria(e);
            e.HasAlternateKey(p => new { p.UsuariaId, p.Id });
            e.Property(p => p.Nome).HasMaxLength(120);
            e.Property(p => p.NomeBusca).HasMaxLength(120);
            e.HasIndex(p => new { p.UsuariaId, p.NomeBusca });
            e.Property(p => p.Contato).HasMaxLength(120);
            e.Property(p => p.Observacoes).HasMaxLength(1000);
            e.HasOne(p => p.Convenio).WithMany().HasForeignKey(p => new { p.UsuariaId, p.ConvenioId })
                .HasPrincipalKey(c => new { c.UsuariaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Sessao>(e =>
        {
            DaUsuaria(e);
            e.HasAlternateKey(s => new { s.UsuariaId, s.Id });
            // paciente com histórico não é apagado
            e.HasOne(s => s.Paciente).WithMany().HasForeignKey(s => new { s.UsuariaId, s.PacienteId })
                .HasPrincipalKey(p => new { p.UsuariaId, p.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(s => s.Convenio).WithMany().HasForeignKey(s => new { s.UsuariaId, s.ConvenioId })
                .HasPrincipalKey(c => new { c.UsuariaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(s => s.Tipo).WithMany().HasForeignKey(s => new { s.UsuariaId, s.TipoId })
                .HasPrincipalKey(t => new { t.UsuariaId, t.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(s => new { s.UsuariaId, s.Data });
            e.HasIndex(s => new { s.PacienteId, s.Data });
        });

        model.Entity<Cobranca>(e =>
        {
            DaUsuaria(e);
            e.HasAlternateKey(c => new { c.UsuariaId, c.Id });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Cobrancas_Origem", "(SessaoId IS NULL) <> (AvaliacaoId IS NULL)");
                t.HasCheckConstraint("CK_Cobrancas_Valor", "ValorCentavos > 0");
            });
            e.Ignore(c => c.Recebido);
            e.HasOne(c => c.Paciente).WithMany().HasForeignKey(c => new { c.UsuariaId, c.PacienteId })
                .HasPrincipalKey(p => new { p.UsuariaId, p.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Sessao).WithOne(s => s.Cobranca).HasForeignKey<Cobranca>(c => new { c.UsuariaId, c.SessaoId })
                .HasPrincipalKey<Sessao>(s => new { s.UsuariaId, s.Id }).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Avaliacao).WithMany(a => a.Parcelas).HasForeignKey(c => new { c.UsuariaId, c.AvaliacaoId })
                .HasPrincipalKey(a => new { a.UsuariaId, a.Id }).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Convenio).WithMany().HasForeignKey(c => new { c.UsuariaId, c.ConvenioId })
                .HasPrincipalKey(v => new { v.UsuariaId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(c => new { c.UsuariaId, c.Competencia });
            e.HasIndex(c => new { c.UsuariaId, c.Vencimento });
            e.HasIndex(c => new { c.PacienteId, c.Vencimento });
        });

        model.Entity<Avaliacao>(e =>
        {
            DaUsuaria(e);
            e.HasAlternateKey(a => new { a.UsuariaId, a.Id });
            e.HasOne(a => a.Paciente).WithMany().HasForeignKey(a => new { a.UsuariaId, a.PacienteId })
                .HasPrincipalKey(p => new { p.UsuariaId, p.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Recebimento>(e =>
        {
            DaUsuaria(e);
            e.HasAlternateKey(r => new { r.UsuariaId, r.Id });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Recebimentos_Pagador", "(PacienteId IS NULL) <> (ConvenioId IS NULL)");
                t.HasCheckConstraint("CK_Recebimentos_Valor", "ValorCentavos > 0");
            });
            e.HasOne(r => r.Paciente).WithMany().HasForeignKey(r => new { r.UsuariaId, r.PacienteId })
                .HasPrincipalKey(p => new { p.UsuariaId, p.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(r => r.Convenio).WithMany().HasForeignKey(r => new { r.UsuariaId, r.ConvenioId })
                .HasPrincipalKey(c => new { c.UsuariaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => new { r.UsuariaId, r.Data });
        });

        model.Entity<Alocacao>(e =>
        {
            DaUsuaria(e);
            e.ToTable(t => t.HasCheckConstraint("CK_Alocacoes_Valor", "ValorCentavos > 0"));
            e.HasOne(a => a.Recebimento).WithMany(r => r.Alocacoes).HasForeignKey(a => new { a.UsuariaId, a.RecebimentoId })
                .HasPrincipalKey(r => new { r.UsuariaId, r.Id }).OnDelete(DeleteBehavior.Cascade);
            // o próprio banco impede apagar uma cobrança com pagamento
            e.HasOne(a => a.Cobranca).WithMany(c => c.Alocacoes).HasForeignKey(a => new { a.UsuariaId, a.CobrancaId })
                .HasPrincipalKey(c => new { c.UsuariaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(a => new { a.RecebimentoId, a.CobrancaId }).IsUnique();
        });

        model.Entity<Convenio>(e =>
        {
            DaUsuaria(e);
            e.HasAlternateKey(c => new { c.UsuariaId, c.Id });
            // NOCASE: "CABEFI" e "Cabefi" são o mesmo convênio
            e.Property(c => c.Nome).HasMaxLength(ConvenioRequest.TamanhoDoNome).UseCollation("NOCASE");
            e.HasIndex(c => new { c.UsuariaId, c.Nome }).IsUnique();
        });

        model.Entity<TipoDoConvenio>(e =>
        {
            DaUsuaria(e);
            e.ToTable("TiposDeConvenio");
            e.HasAlternateKey(t => new { t.UsuariaId, t.Id });
            e.Property(t => t.Nome).HasMaxLength(NovoTipoRequest.TamanhoDoNome).UseCollation("NOCASE");
            e.HasOne(t => t.Convenio).WithMany(c => c.Tipos).HasForeignKey(t => new { t.UsuariaId, t.ConvenioId })
                .HasPrincipalKey(c => new { c.UsuariaId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(t => new { t.ConvenioId, t.Nome }).IsUnique();
        });

        model.Entity<RegraDeValor>(e =>
        {
            DaUsuaria(e);
            e.HasOne(r => r.Tipo).WithMany().HasForeignKey(r => new { r.UsuariaId, r.TipoId })
                .HasPrincipalKey(t => new { t.UsuariaId, t.Id }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => new { r.TipoId, r.VigenteDesde }).IsUnique();
        });
    }

    /// <summary>Filtro pela conta atual e chave para a conta. A conta de um registro não muda depois de gravado.</summary>
    private void DaUsuaria<T>(EntityTypeBuilder<T> e) where T : class, IDaUsuaria
    {
        e.HasQueryFilter(x => x.UsuariaId == UsuariaIdAtual);
        e.HasOne<Usuaria>().WithMany().HasForeignKey(x => x.UsuariaId).OnDelete(DeleteBehavior.Restrict);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        MarcarConta();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        MarcarConta();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Registro novo sem conta recebe a conta atual; com conta, precisa ser a atual (ou não haver conta atual, como na
    /// criação de uma conta). Mudar a conta de um registro gravado é recusado.
    /// </summary>
    private void MarcarConta()
    {
        var atual = conta?.UsuariaId;
        foreach (var entrada in ChangeTracker.Entries<IDaUsuaria>())
        {
            switch (entrada.State)
            {
                case EntityState.Added when entrada.Entity.UsuariaId == 0:
                    // pela entrada, não pela propriedade: vale também com a detecção automática de mudanças desligada
                    entrada.Property(x => x.UsuariaId).CurrentValue = atual
                        ?? throw new InvalidOperationException("Registro novo sem conta: não há conta atual.");
                    break;
                case EntityState.Added when atual is { } id && entrada.Entity.UsuariaId != id:
                    throw new InvalidOperationException("Registro novo de outra conta.");
                case EntityState.Modified when entrada.Property(x => x.UsuariaId).IsModified:
                    throw new InvalidOperationException("A conta de um registro não pode ser trocada.");
            }
        }
    }
}
