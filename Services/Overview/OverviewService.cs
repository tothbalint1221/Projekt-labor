using ServiceManagerApp.Repositories;
using ServiceManagerApp.Services.Users;


namespace ServiceManagerApp.Services.Overview
{
    public class OverviewService : IOverviewService
    {
        private readonly ServiceTicketRepository ticketRepository;

        public OverviewService(ServiceTicketRepository ticketRepository)
        {
            this.ticketRepository = ticketRepository;
        }

        public async Task<OverviewData> GetOverviewAsync(SignedInUser? user)
        {
            if (user is null)
            {
                return new OverviewData();
            }

            bool showAll = user.Role != Role.Technician;
            int? userId = showAll ? null : user.Id;

            var tickets = await ticketRepository.GetOpenTicketsAsync(userId);
            var summeries = tickets.Select(ToSummary).ToList();

            return new OverviewData
            {
                IsSignedIn = true,
                ShowAllTickets = showAll,
                AcceptedCount = summeries.Count(t => t.Status == Status.Accepted),
                DiagnosingCount = summeries.Count(t => t.Status == Status.Diagnosing),
                InRepairCount = summeries.Count(t => t.Status == Status.InRepair),
                FinishedCount = summeries.Count(t => t.Status == Status.Finished),
                ActiveTickets = summeries.Where(t => t.Status != Status.Finished).ToList(),
                ReadyTickets = summeries.Where(t => t.Status == Status.Finished).ToList()

            };

        }

        public const int MinSearchLength = 2;

        public async Task<IReadOnlyList<TicketSummary>> SearchTicketsAsync(SignedInUser? user,
            string searchText)
        {
            //Kijelentkezve, vagy 2 karakternél rövidebb szöveget nem keresünk
            if (user == null || searchText.Trim().Length < MinSearchLength)
            {
                return new List<TicketSummary>();
            }
            // A Technician csak a saját ticketjei között keres
            // ugyanúgy, mint az Overview-ban
            int? userId = user.Role == Role.Technician ? user.Id : null;

            var tickets = await ticketRepository.SearchTicketsAsync(searchText, userId);

            return tickets.Select(ToSummary).ToList();
        }


        private static TicketSummary ToSummary(ServiceTicket ticket) => new()
        {
            Id = ticket.Id,
            CustomerName = ticket.Equipment.Customer.Name,
            CustomerPhone = ticket.Equipment.Customer.PhoneNumber,
            EquipmentName = $"{ticket.Equipment.Brand} {ticket.Equipment.Model}",
            SerialNumber = ticket.Equipment.SerialNumber,
            Status = ticket.Status,
            IntakeDate = ticket.IntakeDate,
            UserId = ticket.UserId,
            AssignedUserName = ticket.User?.Name
        };

        public async Task<ServiceTicket?> GetTicketAsync(int ticketId)
        {
            return await ticketRepository.GetTicketWithDetailsAsync(ticketId);
        }

        public async Task SendStatusEmailAsync(int ticketId)
        {
            var ticket = await ticketRepository.GetTicketWithDetailsAsync(ticketId);
            if (ticket is null)
            {
                throw new InvalidOperationException("This ticket no longer exists.");
            }

            bool statusHasEmail = ticket.Status is Status.Diagnosing
                                               or Status.InRepair
                                               or Status.Finished
                                               or Status.Cancelled;
            if (!statusHasEmail)
            {
                throw new InvalidOperationException("An email cannot be sent for the current service ticket status.");
            }

            var customer = ticket.Equipment.Customer;
            if (string.IsNullOrWhiteSpace(customer.Email))
            {
                throw new InvalidOperationException("The customer does not have an email address.");
            }

            var equipment = ticket.Equipment;
            var equipmentName = $"{equipment.Brand} {equipment.Model} ({equipment.SerialNumber})".Trim();

            var emailSender = new EmailSender(customer.Name, customer.Email, equipmentName, ticket.Price, ticket.Status);
            await emailSender.SendAsync();

            var changeLogEntry = $"{DateTime.Now} - Email sent to: {customer.Email}";
            await ticketRepository.AddEmailSentLogAsync(ticket, changeLogEntry);
        }



    }
}
