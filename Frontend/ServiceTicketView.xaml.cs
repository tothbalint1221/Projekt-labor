using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.IdentityModel.Tokens;
using ServiceManagerApp.Frontend;
using ServiceManagerApp.Repositories;
using ServiceManagerApp.Services.Users;

namespace ServiceManagerApp;

/// <summary>
/// Interaction logic for ServiceTicketView.xaml
/// </summary>
public partial class ServiceTicketView : UserControl
{
    private readonly EquipmentRepository equipmentRepository;
    private readonly UserRepository userRepository;
    private readonly UserSession userSession;
    private readonly ServiceTicketRepository serviceTicketRepository;
    private readonly FaultRepository faultRepository;
    private readonly PartRepository partRepository;
    private readonly TicketPartRepository ticketPartRepository;
    private ObservableCollection<ServiceTicket> serviceTickets = new ObservableCollection<ServiceTicket>();
    public ServiceTicketView(EquipmentRepository equipmentRepository, UserRepository userRepository, UserSession userSession, ServiceTicketRepository serviceTicketRepository, FaultRepository faultRepository, PartRepository partRepository, TicketPartRepository ticketPartRepository)
    {
        InitializeComponent();
        this.equipmentRepository = equipmentRepository;
        this.userRepository = userRepository;
        this.userSession = userSession;
        this.serviceTicketRepository = serviceTicketRepository;
        this.faultRepository = faultRepository;
        this.partRepository = partRepository;
        this.ticketPartRepository = ticketPartRepository;

        Loaded += async (s, e) => await LoadServiceTicketsAsync();
    }

    private async Task LoadServiceTicketsAsync()
    {
        try
        {
            var _serviceTickets = await serviceTicketRepository.GetAllAsync();
            cmbEquipments.ItemsSource = await equipmentRepository.GetAllAsync();

            serviceTickets.Clear();

            if (_serviceTickets != null)
            {
                foreach (var ticket in _serviceTickets)
                {
                    serviceTickets.Add(ticket);
                }
            }

            dataGridServiceTickets.ItemsSource = serviceTickets;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not load equipments:\n\n{ex.Message}",
                "Service Tickets Load Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void BtnAddServiceTicketAsync(object sender, RoutedEventArgs e)
    {
        try
        {
            // Uncomment to disallow technicians adding tickets, wasnt discussed so im letting them create tickets
            //if (userSession.IsSignedIn && userSession.CurrentUser.Role == Role.Technician)
            //{
            //    MessageBox.Show(
            //        "You do not have permission for this action.",
            //        "Permission Denied",
            //        MessageBoxButton.OK,
            //        MessageBoxImage.Warning);
            //    return;
            //}

            if (cmbEquipments.SelectedValue is not int equipmentId)
            {
                MessageBox.Show("Please select an equipment.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await serviceTicketRepository.CreateAsync(new ServiceTicket
            {
                EquipmentId = equipmentId,
                IntakeDate = DateTime.Now,
                ChangeLog = [$"{DateTime.Now} - Ticket Created"]
            });

            await LoadServiceTicketsAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private async void BtnDeleteServiceTicketAsync(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is Button button && button.DataContext is ServiceTicket selectedServiceTicket)
            {
                if (!userSession.IsSignedIn || userSession.CurrentUser.Role == Role.Technician)
                {
                    MessageBox.Show(
                        "You do not have permission for this action.",
                        "Permission Denied",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
                await serviceTicketRepository.DeleteAsync(selectedServiceTicket);

                await LoadServiceTicketsAsync();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private void BtnServiceTicketDetails(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ServiceTicket selectedServiceTicket)
        {
            if (!userSession.IsSignedIn || userSession.CurrentUser.Role == Role.Technician)
            {
                if ( selectedServiceTicket.UserId != userSession.CurrentUser.Id )
                {
                    MessageBox.Show(
                        "You do not have permission for this action.",
                        "Permission Denied",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
            }
            var detailsWindow = new ServiceTicketDetails(selectedServiceTicket, serviceTicketRepository, userRepository, userSession, faultRepository, partRepository, ticketPartRepository)
            {
                Owner = Window.GetWindow(this)
            };
            detailsWindow.ShowDialog();
            dataGridServiceTickets.Items.Refresh();
        }
    }

    private async void BtnSendEmailAsync(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.DataContext is not ServiceTicket selectedServiceTicket)
        {
            return;
        }

        if (!userSession.IsSignedIn || userSession.CurrentUser.Role == Role.Technician)
        {
            MessageBox.Show(
                "You do not have permission for this action.",
                "Permission Denied",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (selectedServiceTicket.Status is not (Status.Diagnosing or Status.InRepair or Status.Finished or Status.Cancelled))
        {
            MessageBox.Show(
                "An email cannot be sent for the current service ticket status.",
                "Email Send Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var customer = selectedServiceTicket.Equipment.Customer;
        if (string.IsNullOrWhiteSpace(customer?.Email))
        {
            MessageBox.Show(
                "The customer does not have an email address.",
                "Email Send Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var equipmentName = $"{selectedServiceTicket.Equipment.Brand} {selectedServiceTicket.Equipment.Model} ({selectedServiceTicket.Equipment.SerialNumber})".Trim();
        var emailSender = new EmailSender(
            customer.Name,
            customer.Email,
            equipmentName,
            selectedServiceTicket.Price,
            selectedServiceTicket.Status);

        button.IsEnabled = false;
        try
        {
            try
            {
                await emailSender.SendAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Could not send the email:\n\n{ex.Message}",
                    "Email Send Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            var changeLogEntry = $"{DateTime.Now} - Email sent to: {customer.Email}";
            try
            {
                await serviceTicketRepository.AddEmailSentLogAsync(selectedServiceTicket, changeLogEntry);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"The email was sent, but its history entry could not be saved:\n\n{ex.Message}",
                    "Email History Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            MessageBox.Show(
                "The email was sent successfully.",
                "Email Sent",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

}