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
/// Interaction logic for EquipmentView.xaml
/// </summary>
public partial class EquipmentView : UserControl
{
    private readonly EquipmentRepository equipmentRepository;
    private readonly CustomerRepository customerRepository;
    private readonly FaultRepository faultRepository;
    private readonly UserSession userSession;
    private ObservableCollection<Equipment> equipments = new ObservableCollection<Equipment>();
    public EquipmentView(EquipmentRepository equipmentRepository, CustomerRepository customerRepository, FaultRepository faultRepository, UserSession userSession)
    {
        InitializeComponent();
        this.equipmentRepository = equipmentRepository;
        this.customerRepository = customerRepository;
        this.faultRepository = faultRepository;
        this.userSession = userSession;

        Loaded += async (s, e) => await LoadEquipmentsAsync();
    }

    private async Task LoadEquipmentsAsync()
    {
        try
        {
            var _equipments = await equipmentRepository.GetAllAsync();
            cmbCustomers.ItemsSource = await customerRepository.GetAllAsync();

            equipments.Clear();

            if (_equipments != null)
            {
                foreach (var customer in _equipments)
                {
                    equipments.Add(customer);
                }
            }

            dataGridEquipments.ItemsSource = equipments;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not load equipments:\n\n{ex.Message}",
                "Equipments Load Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async void BtnAddEquipmentAsync(object sender, RoutedEventArgs e)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(txtModel.Text))
            {
                MessageBox.Show("Please enter a model name.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(txtSerialNumber.Text))
            {
                MessageBox.Show("Please enter a serial number.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (cmbCustomers.SelectedValue is not int customerId)
            {
                MessageBox.Show("Please select a customer.", "Validation Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await equipmentRepository.CreateAsync(new Equipment
            {
                Category = txtCategory.Text ?? string.Empty,
                Brand = txtBrand.Text ?? string.Empty,
                Model = txtModel.Text,
                SerialNumber = txtSerialNumber.Text,
                CustomerId = customerId
            });

            txtCategory?.Clear();
            txtBrand?.Clear();
            txtModel.Clear();
            txtSerialNumber.Clear();

            await LoadEquipmentsAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private async void BtnDeleteEquipmentAsync(object sender, RoutedEventArgs e)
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

        try
        {
            if (sender is Button button && button.DataContext is Equipment selectedEquipment)
            {
                await equipmentRepository.DeleteAsync(selectedEquipment);

                await LoadEquipmentsAsync();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
        }
    }

    private void BtnEquipmentDetails(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is Equipment selectedEquipment)
        {
            var detailsWindow = new EquipmentDetails(selectedEquipment, faultRepository)
            {
                Owner = Window.GetWindow(this)
            };
            detailsWindow.ShowDialog();
        }
    }
}