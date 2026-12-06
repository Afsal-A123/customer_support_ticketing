using HelpDesk360.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HelpDesk360.Infrastructure.Persistence.Configurations;

public sealed class KnowledgeArticleConfiguration : IEntityTypeConfiguration<KnowledgeArticle>
{
    public void Configure(EntityTypeBuilder<KnowledgeArticle> builder)
    {
        builder.ToTable("KnowledgeArticles");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Content).HasMaxLength(32000).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);

        builder.HasIndex(x => new { x.Status, x.Category });
    }
}

public sealed class KnowledgeArticleChunkConfiguration : IEntityTypeConfiguration<KnowledgeArticleChunk>
{
    public void Configure(EntityTypeBuilder<KnowledgeArticleChunk> builder)
    {
        builder.ToTable("KnowledgeArticleChunks");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.SearchDocumentId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.EmbeddingJson).HasColumnType("jsonb");

        builder.HasIndex(x => x.SearchDocumentId).IsUnique();
        builder.HasIndex(x => new { x.ArticleId, x.ChunkIndex }).IsUnique();

        builder.HasOne(x => x.Article)
            .WithMany(a => a.Chunks)
            .HasForeignKey(x => x.ArticleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AiDraftAuditConfiguration : IEntityTypeConfiguration<AiDraftAudit>
{
    public void Configure(EntityTypeBuilder<AiDraftAudit> builder)
    {
        builder.ToTable("AiDraftAudits");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ModelDeployment).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PromptVersion).HasMaxLength(50).IsRequired();
        builder.Property(x => x.RetrievedArticleIdsJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.DraftText).HasMaxLength(8000).IsRequired();

        builder.HasIndex(x => new { x.TicketId, x.CreatedAtUtc });
    }
}
