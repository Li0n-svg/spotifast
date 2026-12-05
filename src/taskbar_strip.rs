//! Windows: the now-playing strip in the taskbar's Widgets spot.
//!
//! The strip is its own small program, `SpotifastTaskbar.exe`, installed
//! beside `spotifast.exe`. It reads and controls playback through Windows'
//! media controls, so Spotifast only starts and stops it. The strip allows one
//! copy of itself, so starting it again is harmless.

/// Whether this installation carries the strip.
pub fn available() -> bool {
    program().is_some()
}

/// Starts the strip, or closes it.
pub fn set(on: bool) {
    #[cfg(windows)]
    if on {
        if let Some(path) = program()
            && let Err(error) = std::process::Command::new(&path).spawn()
        {
            log::warn!("cannot start the taskbar strip: {error}");
        }
    } else {
        close();
    }
    #[cfg(not(windows))]
    let _ = on;
}

fn program() -> Option<std::path::PathBuf> {
    if !cfg!(windows) {
        return None;
    }
    let path = std::env::current_exe()
        .ok()?
        .parent()?
        .join("SpotifastTaskbar.exe");
    path.is_file().then_some(path)
}

/// Asks the strip's hidden window to close, which ends its program.
#[cfg(windows)]
fn close() {
    use windows_sys::Win32::UI::WindowsAndMessaging::{FindWindowW, PostMessageW, WM_CLOSE};
    let title: Vec<u16> = "SpotifastTaskbar".encode_utf16().chain([0]).collect();
    // SAFETY: the title is a NUL-terminated wide string that outlives the
    // calls, and posting WM_CLOSE to a window of another process is allowed.
    unsafe {
        let window = FindWindowW(std::ptr::null(), title.as_ptr());
        if !window.is_null() {
            PostMessageW(window, WM_CLOSE, 0, 0);
        }
    }
}
