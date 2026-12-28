// The shared code speaks of "Win32" where it asks which window is where. On a Mac that is Desktop.
global using Win32 = Raptra.Native.Desktop;
global using Dispatcher = Avalonia.Threading.Dispatcher;
global using DispatcherPriority = Avalonia.Threading.DispatcherPriority;
global using DispatcherTimer = Avalonia.Threading.DispatcherTimer;
