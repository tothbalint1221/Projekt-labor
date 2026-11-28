using Microsoft.EntityFrameworkCore;
using ServiceManagerApp.Repositories;
using ServiceManagerApp.Services.Overview;
using ServiceManagerApp.Services.Users;

namespace ServiceManagerApp.Tests;

public class OverviewServiceTests
{
    private static AppDbContext CreateEmptyDatabase()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static OverviewService CreateService(AppDbContext context)
    {
        var ticketRepository = new ServiceTicketRepository(context);
        return new OverviewService(ticketRepository);
    }

    private static ServiceTicket CreateTicket(string customerName, Status status, User? assignedUser)
    {
        var customer = new Customer
        {
            Name = customerName,
            PhoneNumber = "06301234567",
            Email = $"{customerName}@test.hu"
        };

        var equipment = new Equipment
        {
            Customer = customer,
            Brand = "Dell",
            Model = "XPS",
            SerialNumber = $"SN-{customerName}"
        };

        return new ServiceTicket
        {
            Equipment = equipment,
            Status = status,
            User = assignedUser,
            IntakeDate = DateTime.Now
        };
    }

    [Fact]
    public async Task Technician_SeesOnlyOwnTickets()
    {
        using var context = CreateEmptyDatabase();

        var bela = new User { Name = "Bela", Role = Role.Technician };
        var geza = new User { Name = "Geza", Role = Role.Technician };

        context.ServiceTickets.Add(CreateTicket("Kovacs", Status.InRepair, bela));
        context.ServiceTickets.Add(CreateTicket("Nagy", Status.InRepair, geza));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var signedInBela = new SignedInUser(bela.Id, bela.Name, Role.Technician);

        var overview = await service.GetOverviewAsync(signedInBela);

        Assert.Single(overview.ActiveTickets);
        Assert.Equal("Kovacs", overview.ActiveTickets[0].CustomerName);
    }

    [Fact]
    public async Task Clerk_SeesAllTickets_IncludingUnassigned()
    {
        using var context = CreateEmptyDatabase();

        var bela = new User { Name = "Béla", Role = Role.Technician };
        var geza = new User { Name = "Géza", Role = Role.Technician };

        context.ServiceTickets.Add(CreateTicket("Kovács", Status.InRepair, bela));
        context.ServiceTickets.Add(CreateTicket("Nagy", Status.Diagnosing, geza));
        context.ServiceTickets.Add(CreateTicket("Szabó", Status.Accepted, null));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var signedInClerk = new SignedInUser(99, "Clerk", Role.Clerk);

        var overview = await service.GetOverviewAsync(signedInClerk);

        Assert.Equal(3, overview.ActiveTickets.Count);
        Assert.Contains(overview.ActiveTickets, ticket => ticket.CustomerName == "Szabó");
        Assert.True(overview.ShowAllTickets);
    }

    [Fact]
    public async Task NoUser_SeesNothing()
    {
        using var context = CreateEmptyDatabase();

        context.ServiceTickets.Add(CreateTicket("Kovacs", Status.InRepair, null));
        context.ServiceTickets.Add(CreateTicket("Nagy", Status.Finished, null));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var overview = await service.GetOverviewAsync(null);

        Assert.False(overview.IsSignedIn);
        Assert.Empty(overview.ActiveTickets);
        Assert.Empty(overview.ReadyTickets);
    }

    [Fact]
    public async Task Overview_SortsTicketsByStatus()
    {
        using var context = CreateEmptyDatabase();

        context.ServiceTickets.Add(CreateTicket("Accepted1", Status.Accepted, null));
        context.ServiceTickets.Add(CreateTicket("Diagnosing1", Status.Diagnosing, null));
        context.ServiceTickets.Add(CreateTicket("InRepair1", Status.InRepair, null));
        context.ServiceTickets.Add(CreateTicket("InRepair2", Status.InRepair, null));
        context.ServiceTickets.Add(CreateTicket("Finished1", Status.Finished, null));
        context.ServiceTickets.Add(CreateTicket("HandedOver1", Status.HandedOver, null));
        context.ServiceTickets.Add(CreateTicket("Cancelled1", Status.Cancelled, null));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var signedInClerk = new SignedInUser(99, "Clerk", Role.Clerk);

        var overview = await service.GetOverviewAsync(signedInClerk);

        Assert.Equal(1, overview.AcceptedCount);
        Assert.Equal(1, overview.DiagnosingCount);
        Assert.Equal(2, overview.InRepairCount);
        Assert.Equal(1, overview.FinishedCount);

        Assert.Equal(4, overview.ActiveTickets.Count);
        Assert.Single(overview.ReadyTickets);
        Assert.Equal("Finished1", overview.ReadyTickets[0].CustomerName);

        var allShownTickets = overview.ActiveTickets.Concat(overview.ReadyTickets).ToList();
        Assert.DoesNotContain(allShownTickets, ticket => ticket.Status == Status.HandedOver);
        Assert.DoesNotContain(allShownTickets, ticket => ticket.Status == Status.Cancelled);
    }

    [Fact]
    public async Task StatusChangedToFinished_MovesTicketToReadyList()
    {
        using var context = CreateEmptyDatabase();

        var bela = new User { Name = "Bela", Role = Role.Technician };
        var ticket = CreateTicket("Kovacs", Status.InRepair, bela);
        context.ServiceTickets.Add(ticket);
        await context.SaveChangesAsync();

        var ticketRepository = new ServiceTicketRepository(context);
        var service = new OverviewService(ticketRepository);
        var signedInBela = new SignedInUser(bela.Id, bela.Name, Role.Technician);

        await ticketRepository.UpdateStatusAsync(ticket, Status.Finished, "Status changed to Finished");

        var overview = await service.GetOverviewAsync(signedInBela);

        Assert.Empty(overview.ActiveTickets);
        Assert.Single(overview.ReadyTickets);
        Assert.Equal(1, overview.FinishedCount);
    }

    [Theory]
    [InlineData("lajos")]       // nev kisbetűvel
    [InlineData("KOVÁCS")]      // név, nagybetűvel, ékezettel
    [InlineData("0670111")]     // telefonszám eleje
    [InlineData("sn-kovács")]   // sorozatszám ékezettel
    [InlineData("bela")]        // technikus neve
    public async Task Search_FindsTicketByDifferentFields(string searchText)
    {
        using var context = CreateEmptyDatabase();

        var bela = new User { Name = "Bela", Role = Role.Technician };
        var geza = new User { Name = "Geza", Role = Role.Technician };

        var kovacsTicket = CreateTicket("Kovács Lajos", Status.InRepair, bela);
        kovacsTicket.Equipment.Customer.PhoneNumber = "06701112233";

        context.ServiceTickets.Add(kovacsTicket);
        context.ServiceTickets.Add(CreateTicket("Nagy Peter", Status.InRepair, geza));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var signedInClerk = new SignedInUser(99, "Clerk", Role.Clerk);

        var results = await service.SearchTicketsAsync(signedInClerk, searchText);

        Assert.Single(results);
        Assert.Equal("Kovács Lajos", results[0].CustomerName);
    }

    [Fact]
    public async Task Search_Technician_DoesNotFindOthersTickets()
    {
        using var context = CreateEmptyDatabase();

        var bela = new User { Name = "Bela", Role = Role.Technician };
        var geza = new User { Name = "Geza", Role = Role.Technician };

        context.ServiceTickets.Add(CreateTicket("Kovacs Anna", Status.InRepair, bela));
        context.ServiceTickets.Add(CreateTicket("Kovacs Peter", Status.InRepair, geza));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var signedInBela = new SignedInUser(bela.Id, bela.Name, Role.Technician);

        var results = await service.SearchTicketsAsync(signedInBela, "kovacs");

        Assert.Single(results);
        Assert.Equal("Kovacs Anna", results[0].CustomerName);
    }

    [Fact]
    public async Task Search_TooShortText_ReturnsEmpty()
    {
        using var context = CreateEmptyDatabase();

        context.ServiceTickets.Add(CreateTicket("Kovacs", Status.InRepair, null));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var signedInClerk = new SignedInUser(99, "Clerk", Role.Clerk);

        var results = await service.SearchTicketsAsync(signedInClerk, "  k  ");

        Assert.Empty(results);
    }
}