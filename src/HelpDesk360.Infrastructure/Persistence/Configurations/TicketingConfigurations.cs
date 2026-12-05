using HelpDesk360.Domain.Entities;
using HelpDesk360.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HelpDesk360.Infrastructure.Persistence.Configurations;

public sealed class PriorityConfiguration : IEntityTypeConfiguration<Priority>
{
    public void Configure(EntityTypeBuilder<Priority> builder)
    {
        builder.ToTable("Priorities");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(50).IsRequired();
        builder.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> builder)
    {
        builder.ToTable("SlaPolicies");
        builder.HasKey(x => x.Id);

        builder.HasOne(x => x.Priority)
            .WithMany(x => x.SlaPolicies)
            .HasForeignKey(x => x.PriorityId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.PriorityId, x.IsActive });
    }
}

public sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("Tickets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.TicketNumber).HasMaxLength(32).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Subject).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(8000).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Channel).HasConversion<string>().HasMaxLength(16);

        builder.HasIndex(x => x.TicketNumber).IsUnique();
        builder.HasIndex(x => new { x.CustomerId, x.CreatedAtUtc });
        builder.HasIndex(x => new { x.AssignedAgentId, x.Status });

        builder.HasOne(x => x.Customer)
            .WithMany(x => x.Tickets)
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.AssignedAgent)
            .WithMany(x => x.AssignedTickets)
            .HasForeignKey(x => x.AssignedAgentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Priority)
            .WithMany()
            .HasForeignKey(x => x.PriorityId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TicketSlaInstanceConfiguration : IEntityTypeConfiguration<TicketSlaInstance>
{
    public void Configure(EntityTypeBuilder<TicketSlaInstance> builder)
    {
        builder.ToTable("TicketSlaInstances");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.PolicySnapshotJson).HasColumnType("jsonb").IsRequired();

        builder.HasIndex(x => x.TicketId).IsUnique();
        builder.HasOne(x => x.Ticket)
            .WithOne(x => x.SlaInstance)
            .HasForeignKey<TicketSlaInstance>(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TicketReplyConfiguration : IEntityTypeConfiguration<TicketReply>
{
    public void Configure(EntityTypeBuilder<TicketReply> builder)
    {
        builder.ToTable("TicketReplies");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Message).HasMaxLength(8000).IsRequired();
        builder.Property(x => x.Visibility).HasConversion<string>().HasMaxLength(16);

        builder.HasIndex(x => new { x.TicketId, x.CreatedAtUtc });
        builder.HasOne(x => x.Ticket)
            .WithMany(x => x.Replies)
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.SenderUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class TicketAttachmentConfiguration : IEntityTypeConfiguration<TicketAttachment>
{
    public void Configure(EntityTypeBuilder<TicketAttachment> builder)
    {
        builder.ToTable("TicketAttachments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
        builder.Property(x => x.StorageKey).HasMaxLength(512).IsRequired();

        builder.HasOne(x => x.Ticket)
            .WithMany(x => x.Attachments)
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Reply)
            .WithMany(x => x.Attachments)
            .HasForeignKey(x => x.ReplyId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class TicketAssignmentConfiguration : IEntityTypeConfiguration<TicketAssignment>
{
    public void Configure(EntityTypeBuilder<TicketAssignment> builder)
    {
        builder.ToTable("TicketAssignments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Reason).HasMaxLength(200).IsRequired();

        builder.HasIndex(x => new { x.TicketId, x.AssignedAtUtc });

        builder.HasOne(x => x.Ticket)
            .WithMany(x => x.Assignments)
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Agent)
            .WithMany()
            .HasForeignKey(x => x.AgentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AssignmentStateConfiguration : IEntityTypeConfiguration<AssignmentState>
{
    public void Configure(EntityTypeBuilder<AssignmentState> builder)
    {
        builder.ToTable("AssignmentStates");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.TeamId).IsUnique();

        builder.HasOne(x => x.Team)
            .WithOne(x => x.AssignmentState)
            .HasForeignKey<AssignmentState>(x => x.TeamId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TicketEscalationConfiguration : IEntityTypeConfiguration<TicketEscalation>
{
    public void Configure(EntityTypeBuilder<TicketEscalation> builder)
    {
        builder.ToTable("TicketEscalations");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EscalationType).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Reason).HasMaxLength(500).IsRequired();

        builder.HasOne(x => x.Ticket)
            .WithMany(x => x.Escalations)
            .HasForeignKey(x => x.TicketId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();

        builder.HasIndex(x => new { x.AggregateId, x.CreatedAtUtc });
    }
}

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).HasMaxLength(150).IsRequired();
        builder.Property(x => x.PayloadJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(1000);

        builder.HasIndex(x => x.EventId).IsUnique();
        builder.HasIndex(x => new { x.ProcessedAtUtc, x.DeadLetteredAtUtc });
    }
}

public sealed class ProcessedEventConfiguration : IEntityTypeConfiguration<ProcessedEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedEvent> builder)
    {
        builder.ToTable("ProcessedEvents");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ConsumerName).HasMaxLength(120).IsRequired();
        builder.Property(x => x.EventType).HasMaxLength(150).IsRequired();

        builder.HasIndex(x => new { x.EventId, x.ConsumerName }).IsUnique();
    }
}
