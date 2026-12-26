using System;
using System.Collections.Generic;
using Autodesk.Revit.UI;

namespace SignoffBIM.Revit;

/// <summary>
/// The window stays open while the user works, so its buttons cannot call Revit directly.
/// Work is queued here and Revit runs it when it is ready (the ExternalEvent pattern).
/// Everything here runs on Revit's own thread.
/// </summary>
public sealed class RevitBridge : IExternalEventHandler, IDisposable
{
    private readonly Queue<Action<UIApplication>> _queue = new();
    private readonly ExternalEvent _event;
    private readonly Func<ExternalEventRequest> _raise;
    private bool _closed;

    /// <summary>Set by the window, so errors appear on top of it instead of hidden behind it.</summary>
    public Action<string> ShowError { get; set; } = message => TaskDialog.Show("SignoffBIM", message);

    /// <param name="raise">How to ask Revit. Only the tests set it.</param>
    public RevitBridge(Func<ExternalEventRequest>? raise = null)
    {
        _event = ExternalEvent.Create(this);
        _raise = raise ?? _event.Raise;
    }

    /// <summary>False if Revit refuses. The work is then forgotten, so it cannot surprise the user later.</summary>
    public bool Run(Action<UIApplication> work)
    {
        if (_closed) return false;
        _queue.Enqueue(work);
        // Pending means that an earlier request is still waiting. It runs everything in the queue.
        if (_raise() is ExternalEventRequest.Accepted or ExternalEventRequest.Pending) return true;
        _queue.Clear();
        ShowError("Revit did not accept the request, so nothing was done. Please try again.");
        return false;
    }

    public void Execute(UIApplication app)
    {
        while (!_closed && _queue.TryDequeue(out Action<UIApplication>? work))
        {
            try { work(app); }
            catch (Exception ex) { if (!_closed) ShowError(ex.Message); }
        }
    }

    public string GetName() => "SignoffBIM";

    /// <summary>Forgets what has not run yet. Revit can still run a request after its window has closed.</summary>
    public void Dispose()
    {
        _closed = true;
        _queue.Clear();
        _event.Dispose();
    }
}
