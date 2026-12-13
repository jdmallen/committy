using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace JDMallen.Committy;

/// <summary>
/// Watches the terminal for a skip key (Esc or s) while the hook waits on
/// the provider. Disposing it stops watching and gives the terminal back as
/// it was.
/// </summary>
public interface ISkipKeyListener : IAsyncDisposable
{
	/// <summary>Completes when a skip key is pressed; may never complete.</summary>
	Task Pressed { get; }
}

/// <summary>No terminal to watch: <see cref="Pressed" /> never completes.</summary>
public sealed class NullSkipKeyListener : ISkipKeyListener
{
	public static NullSkipKeyListener Instance { get; } = new();

	private NullSkipKeyListener()
	{
	}

	public Task Pressed { get; } =
		new TaskCompletionSource(
				TaskCreationOptions.RunContinuationsAsynchronously)
			.Task;

	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// Starts the listener for this platform: the terminal's on Unix when git
/// was run from one, else <see cref="NullSkipKeyListener" />.
/// </summary>
public static class SkipKeyListener
{
	/// <summary>
	/// Never throws: anything unusual means no listener, and the hook runs as
	/// it always has.
	/// </summary>
	public static async Task<ISkipKeyListener> StartAsync(
		CancellationToken cancellationToken = default)
	{
		// Windows: Git Bash's terminal (mintty) is no Windows console, so
		// there is no reliable way to read keys from inside a hook.
		// Redirected stderr: a GUI client that inherited a terminal would
		// never show the prompt, so a keypress there would be a surprise.
		if (OperatingSystem.IsWindows() || Console.IsErrorRedirected)
		{
			return NullSkipKeyListener.Instance;
		}

		try
		{
			return await TerminalSkipKeyListener.TryStartAsync(
					cancellationToken)
				?? (ISkipKeyListener)NullSkipKeyListener.Instance;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			return NullSkipKeyListener.Instance;
		}
	}
}

/// <summary>
/// Reads keys from <c>/dev/tty</c>, since git gives hooks
/// <c>/dev/null</c> for stdin. The terminal is switched to non-canonical,
/// no-echo mode with a 0.1 s read timeout, through <c>stty</c> so nothing
/// depends on the platform's <c>termios</c> layout. Signals still work, so
/// Ctrl+C still aborts the commit.
/// </summary>
internal sealed class TerminalSkipKeyListener : ISkipKeyListener
{
	private const string TTY = "/dev/tty";
	private const byte ESCAPE = 0x1b;

	private const string PROMPT =
		"committy: generating... (Esc or s to skip)";

	/// <summary>Moves to the start of the line and clears it.</summary>
	private const string CLEAR_LINE = "\r\e[K";

	private readonly FileStream _tty;
	private readonly string _savedMode;

	private readonly TaskCompletionSource _pressed =
		new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly CancellationTokenSource _stop = new();
	private readonly List<PosixSignalRegistration> _signals = [];
	private Task _readLoop = Task.CompletedTask;
	private bool _raw;
	private int _restored;

	private TerminalSkipKeyListener(FileStream tty, string savedMode)
	{
		_tty = tty;
		_savedMode = savedMode;
	}

	public Task Pressed => _pressed.Task;

	/// <summary>
	/// Null when there is no terminal (an IDE, a GUI client, CI) or
	/// <c>stty</c> fails.
	/// </summary>
	public static async Task<TerminalSkipKeyListener?> TryStartAsync(
		CancellationToken cancellationToken)
	{
		FileStream tty;
		try
		{
			// No buffering: each read must return as soon as a key arrives.
			tty = new FileStream(
				TTY,
				FileMode.Open,
				FileAccess.ReadWrite,
				FileShare.ReadWrite,
				0);
		}
		catch (Exception ex) when (ex is IOException
									   or UnauthorizedAccessException)
		{
			return null;
		}

		ProcessTextOutput saved = await SttyAsync(["-g"], cancellationToken);
		string savedMode = saved.StandardOutput.Trim();

		if (saved.ExitStatus.ExitCode != 0 || savedMode.Length == 0)
		{
			await tty.DisposeAsync();

			return null;
		}

		var listener = new TerminalSkipKeyListener(tty, savedMode);

		foreach (PosixSignal signal in (PosixSignal[])
				 [PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGHUP])
		{
			// Restores the terminal and lets the signal do what it would
			// have done anyway.
			listener._signals.Add(
				PosixSignalRegistration.Create(
					signal,
					_ => listener.Restore()));
		}

		ProcessTextOutput raw = await SttyAsync(
			["-icanon", "-echo", "min", "0", "time", "1"],
			cancellationToken);

		if (raw.ExitStatus.ExitCode != 0)
		{
			await listener.DisposeAsync();

			return null;
		}

		listener._raw = true;
		listener.Write(PROMPT);
		listener._readLoop = Task.Run(
			listener.ReadLoop,
			CancellationToken.None);

		return listener;
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		await _readLoop;
		Restore();

		foreach (PosixSignalRegistration registration in _signals)
		{
			registration.Dispose();
		}

		await _tty.DisposeAsync();
		_stop.Dispose();
	}

	private void ReadLoop()
	{
		while (!_stop.IsCancellationRequested)
		{
			int key = ReadByte();

			switch (key)
			{
				case 's' or 'S':
					_pressed.TrySetResult();

					return;

				// Arrow and function keys start with Esc too, followed at once by
				// [ or O; only a lone Esc skips.
				case ESCAPE:
					{
						int next = ReadByte();

						if (next < 0)
						{
							_pressed.TrySetResult();

							return;
						}

						Drain();

						break;
					}
			}
		}
	}

	/// <summary>
	/// One key, or -1 when none arrived within the 0.1 s read timeout.
	/// </summary>
	private int ReadByte()
	{
		Span<byte> buffer = stackalloc byte[1];

		try
		{
			return _tty.Read(buffer) == 1 ? buffer[0] : -1;
		}
		catch (IOException)
		{
			return -1;
		}
	}

	/// <summary>Discards keys already typed.</summary>
	private void Drain()
	{
		while (ReadByte() >= 0)
		{
		}
	}

	/// <summary>
	/// Gives the terminal back: clears the prompt, drops keys typed after the
	/// last read so none land in the editor, and puts back the saved mode.
	/// Runs once, from dispose or a signal handler, whichever comes first.
	/// </summary>
	private void Restore()
	{
		if (Interlocked.Exchange(ref _restored, 1) != 0)
		{
			return;
		}

		try
		{
			// Only in raw mode, where reads time out (a canonical read waits
			// for Enter), and only once the read loop has stopped.
			if (_raw && _readLoop.IsCompleted)
			{
				Drain();
			}

			if (_raw)
			{
				Write(CLEAR_LINE);
			}
		}
		catch (Exception ex) when (ex is IOException
									   or ObjectDisposedException)
		{
			// Best effort: the mode still has to be put back.
		}

		try
		{
			using Process? stty = Process.Start(SttyStartInfo([_savedMode]));
			stty?.WaitForExit(TimeSpan.FromSeconds(2));
		}
		catch (Exception ex) when (ex is InvalidOperationException
									   or System.ComponentModel.Win32Exception)
		{
			// Nothing more to try; `stty sane` or `reset` fixes the terminal.
		}
	}

	private void Write(string text)
	{
		_tty.Write(Encoding.UTF8.GetBytes(text));
		_tty.Flush();
	}

	private static Task<ProcessTextOutput> SttyAsync(
		string[] arguments,
		CancellationToken cancellationToken) =>
		Process.RunAndCaptureTextAsync(
			SttyStartInfo(arguments),
			cancellationToken);

	/// <summary>
	/// Runs <c>stty</c> on the terminal itself: the hook's own stdin is
	/// <c>/dev/null</c>. Arguments are passed through <c>"$@"</c>, never
	/// pasted into the script.
	/// </summary>
	private static ProcessStartInfo SttyStartInfo(string[] arguments) =>
		Git.CaptureStartInfo(
			"sh",
			["-c", $"stty \"$@\" < {TTY}", "sh", .. arguments]);
}
