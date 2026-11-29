//! What a caller says about running a query in parallel (docs/RUST-API.md, "Parallelism"; C#'s
//! `ParallelOptions` and `CancellationToken`).

use std::fmt;
use std::sync::Arc;
use std::sync::atomic::{AtomicBool, Ordering};

/// How a `_with` query may run in parallel, as C#'s `ParallelOptions`: on every core by default,
/// on at most `n` threads with [`threads`](ParallelOptions::threads), and cancellable with
/// [`with_cancellation`](ParallelOptions::with_cancellation). The results are those of the
/// sequential query, always.
///
/// `ParallelOptions::default()` runs on rayon's current pool: the global one, or the caller's own
/// when the query is called inside `pool.install(...)`. `threads(n)` runs the whole query in a
/// pool of `n` threads, built once per `n` and reused, so that every loop the query nests keeps
/// the limit. `threads(1)` runs on one thread, and can still be cancelled.
///
/// ```
/// use beacon_attraction::{CancellationToken, ParallelOptions};
///
/// let token = CancellationToken::new();
/// let options = ParallelOptions::threads(4).with_cancellation(token.clone());
/// assert_eq!(options.max_threads(), Some(4));
/// token.cancel(); // from any thread: the query returns Err(Cancelled) soon after
/// assert!(token.is_cancelled());
/// ```
#[derive(Clone, Debug, Default)]
pub struct ParallelOptions {
    /// `None`: every core of the current pool.
    threads: Option<usize>,
    cancellation: Option<CancellationToken>,
}

impl ParallelOptions {
    /// At most `threads` threads.
    ///
    /// # Panics
    ///
    /// If `threads` is 0.
    pub fn threads(threads: usize) -> ParallelOptions {
        assert!(threads >= 1, "a query runs on at least one thread");
        ParallelOptions {
            threads: Some(threads),
            cancellation: None,
        }
    }

    /// These options, cancelled when `token` is.
    pub fn with_cancellation(self, token: CancellationToken) -> ParallelOptions {
        ParallelOptions {
            cancellation: Some(token),
            ..self
        }
    }

    /// The most threads a query may use: `None` for every core of the current pool.
    pub fn max_threads(&self) -> Option<usize> {
        self.threads
    }

    /// Whether the options' token, if any, has been cancelled.
    pub(crate) fn is_cancelled(&self) -> bool {
        self.cancellation
            .as_ref()
            .is_some_and(CancellationToken::is_cancelled)
    }

    /// `Err(Cancelled)` once the options' token is cancelled.
    pub(crate) fn check(&self) -> Result<(), Cancelled> {
        if self.is_cancelled() {
            return Err(Cancelled);
        }
        Ok(())
    }
}

/// The message of the `expect` on a query run without options: nothing can cancel it.
pub(crate) const NEVER_CANCELLED: &str = "a query without options is never cancelled";

/// A flag that cancels the queries given it, as C#'s `CancellationToken`. Clones share the flag:
/// cancel one, and every query holding any of them stops soon after, returning `Err(Cancelled)`.
#[derive(Clone, Debug, Default)]
pub struct CancellationToken(Arc<AtomicBool>);

impl CancellationToken {
    /// A token not cancelled yet.
    pub fn new() -> CancellationToken {
        CancellationToken::default()
    }

    /// Cancels every query given this token or a clone of it.
    pub fn cancel(&self) {
        self.0.store(true, Ordering::Relaxed);
    }

    /// Whether the token has been cancelled.
    pub fn is_cancelled(&self) -> bool {
        self.0.load(Ordering::Relaxed)
    }
}

/// A query was cancelled through its [`CancellationToken`] before it finished, as C#'s
/// `OperationCanceledException`.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Cancelled;

impl fmt::Display for Cancelled {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str("the query was cancelled")
    }
}

impl std::error::Error for Cancelled {}
