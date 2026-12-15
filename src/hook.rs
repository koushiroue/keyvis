use eframe::egui;
use std::sync::mpsc::{self, Receiver, Sender};
use std::sync::{Mutex, OnceLock};
use std::thread::{self, JoinHandle};
use windows_sys::Win32::Foundation::{LPARAM, LRESULT, WPARAM};
use windows_sys::Win32::System::LibraryLoader::GetModuleHandleW;
use windows_sys::Win32::System::Threading::GetCurrentThreadId;
use windows_sys::Win32::UI::WindowsAndMessaging::{
    CallNextHookEx, DispatchMessageW, GetMessageW, KBDLLHOOKSTRUCT, MSG, PostThreadMessageW,
    SetWindowsHookExW, TranslateMessage, UnhookWindowsHookEx, WH_KEYBOARD_LL, WM_KEYDOWN,
    WM_KEYUP, WM_QUIT, WM_SYSKEYDOWN, WM_SYSKEYUP,
};

#[derive(Debug, Clone, Copy)]
pub struct KeyEvent {
    pub vk_code: i32,
    pub is_pressed: bool,
}

struct HookTarget {
    sender: Sender<KeyEvent>,
    ctx: egui::Context,
}

static HOOK_TARGET: OnceLock<Mutex<Option<HookTarget>>> = OnceLock::new();

pub struct GlobalKeyboardHook {
    thread_id: u32,
    join_handle: Option<JoinHandle<()>>,
    receiver: Receiver<KeyEvent>,
}

impl GlobalKeyboardHook {
    pub fn start(ctx: egui::Context) -> Self {
        let (tx, rx) = mpsc::channel();
        let target_lock = HOOK_TARGET.get_or_init(|| Mutex::new(None));
        if let Ok(mut guard) = target_lock.lock() {
            *guard = Some(HookTarget {
                sender: tx,
                ctx,
            });
        }

        let (tid_tx, tid_rx) = mpsc::channel();
        let join_handle = thread::spawn(move || unsafe {
            let tid = GetCurrentThreadId();
            let _ = tid_tx.send(tid);

            let h_mod = GetModuleHandleW(std::ptr::null());
            let hook = SetWindowsHookExW(WH_KEYBOARD_LL, Some(hook_callback), h_mod, 0);

            let mut msg: MSG = std::mem::zeroed();
            while GetMessageW(&mut msg, std::ptr::null_mut(), 0, 0) > 0 {
                TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }

            if !hook.is_null() {
                UnhookWindowsHookEx(hook);
            }
        });

        let thread_id = tid_rx.recv().unwrap_or(0);
        Self {
            thread_id,
            join_handle: Some(join_handle),
            receiver: rx,
        }
    }

    pub fn try_recv(&self) -> Option<KeyEvent> {
        self.receiver.try_recv().ok()
    }
}

impl Drop for GlobalKeyboardHook {
    fn drop(&mut self) {
        if let Some(lock) = HOOK_TARGET.get() {
            if let Ok(mut guard) = lock.lock() {
                *guard = None;
            }
        }
        if self.thread_id != 0 {
            unsafe {
                PostThreadMessageW(self.thread_id, WM_QUIT, 0, 0);
            }
        }
        if let Some(handle) = self.join_handle.take() {
            let _ = handle.join();
        }
    }
}

unsafe extern "system" fn hook_callback(code: i32, w_param: WPARAM, l_param: LPARAM) -> LRESULT {
    if code >= 0 {
        let msg = w_param as u32;
        let is_down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
        let is_up = msg == WM_KEYUP || msg == WM_SYSKEYUP;

        if is_down || is_up {
            let info = &*(l_param as *const KBDLLHOOKSTRUCT);
            if let Some(lock) = HOOK_TARGET.get() {
                if let Ok(guard) = lock.lock() {
                    if let Some(target) = guard.as_ref() {
                        let _ = target.sender.send(KeyEvent {
                            vk_code: info.vkCode as i32,
                            is_pressed: is_down,
                        });
                        target.ctx.request_repaint();
                    }
                }
            }
        }
    }
    CallNextHookEx(std::ptr::null_mut(), code, w_param, l_param)
}

