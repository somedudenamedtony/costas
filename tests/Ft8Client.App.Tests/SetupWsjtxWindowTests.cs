// Costas - a station-centric FT8/FT4 client.
// Copyright (C) 2026 Costas contributors
//
// This program is free software: you can redistribute it and/or modify it under the terms of the
// GNU General Public License as published by the Free Software Foundation, either version 3 of the
// License, or (at your option) any later version. This program is distributed WITHOUT ANY WARRANTY;
// see the GNU General Public License in LICENSE for details.


using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Ft8Client.App.ViewModels;
using Ft8Client.App.Views;
using Ft8Client.Data.Database;
using Ft8Client.Data.Wsjtx;
using Ft8Client.Rig;
using Microsoft.Data.Sqlite;

namespace Ft8Client.App.Tests;

public class SetupWsjtxWindowTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("COM7")]
    public async Task ApplyWsjtx_DtrKeying_PttPortDropDownShowsTheChoice(string? pttPort)
    {
        var dir = Path.Combine(Path.GetTempPath(), "costas-setupwsjtxwin-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        SqliteDatabase? database = null;
        try
        {
            await using var host = await AppHost.StartAsync(TestHost.Args(dir));
            database = host.Database;
            var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SetupWsjtxWindowTests).Assembly);
            await session.DispatchThenStop(host, () =>
            {
                var vm = new SetupViewModel(host);
                vm.UseModelsForTests([new HamlibModel(3073, "Icom", "IC-7300", "Stable")]);
                var window = new SetupWindow { DataContext = vm };
                window.Show();
                try
                {
                    Settle(window);
                    vm.ApplyWsjtx(new WsjtxConfiguration
                    {
                        Name = "Default", Callsign = "K1ABC", Grid = "FN42", Rig = "Icom IC-7300",
                        SerialPort = "COM9", Baud = 4800, Ptt = "dtr", PttPort = pttPort,
                    });
                    vm.Step = 1;
                    Settle(window);

                    var combo = window.GetVisualDescendants().OfType<ComboBox>()
                        .Single(c => ReferenceEquals(c.ItemsSource, vm.PttPortChoices));
                    combo.IsVisible.Should().BeTrue();
                    // Applied while the Station step shows and the drop-down is hidden (keying by CAT until then): it must not be blank.
                    combo.SelectedItem.Should().Be(pttPort ?? vm.PttPortChoices[0]);
                }
                finally
                {
                    window.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            if (database is not null)
            {
                using var connection = database.Open();
                SqliteConnection.ClearPool(connection);
            }
            AppearanceTests.DeleteWhenSettled(dir);
        }
    }

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
