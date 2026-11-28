//! The loops that run in parallel when the caller asks for it (C#'s `ParallelLoop`).

use std::collections::HashMap;
use std::sync::{Arc, Mutex, OnceLock};

use rayon::prelude::*;
use rayon::{ThreadPool, ThreadPoolBuilder};

use super::parallel_options::{Cancelled, ParallelOptions};

/// Below this many items a loop runs sequentially, even when parallel is asked for: a parallel
/// loop costs a few microseconds to start. C#'s measured value, for items of about one steepest
/// step, until Rust measures its own; a loop with heavier items passes its own minimum.
pub(crate) const MIN_PARALLEL_COUNT: usize = 256;

/// Runs `work` where `options` say: in the pool of their thread count, built once per count and
/// kept, so that every loop it nests stays within the limit; or, with no count, in rayon's
/// current pool.
pub(crate) fn run_with<R: Send>(options: &ParallelOptions, work: impl FnOnce() -> R + Send) -> R {
    let Some(threads) = options.max_threads() else {
        return work();
    };
    pool(threads).install(work)
}

/// The pool of `threads` threads, built the first time it is asked for.
fn pool(threads: usize) -> Arc<ThreadPool> {
    static POOLS: OnceLock<Mutex<HashMap<usize, Arc<ThreadPool>>>> = OnceLock::new();
    let mut pools = POOLS
        .get_or_init(Mutex::default)
        .lock()
        .expect("no pool panics while held");
    let build = || {
        Arc::new(
            ThreadPoolBuilder::new()
                .num_threads(threads)
                .build()
                .expect("a thread pool of a few threads"),
        )
    };
    pools.entry(threads).or_insert_with(build).clone()
}

/// `body` on each of `items`, the results in their order: in parallel when `parallel` is given
/// and there are at least `min_parallel` items, otherwise a plain loop. Either way each item runs
/// exactly once, and the options' token is checked at each one, so a cancelled loop returns
/// `Err(Cancelled)` soon after.
pub(crate) fn map<I: Send, R: Send>(
    items: Vec<I>,
    parallel: Option<&ParallelOptions>,
    min_parallel: usize,
    body: impl Fn(I) -> R + Sync + Send,
) -> Result<Vec<R>, Cancelled> {
    let run = |item: I| -> Result<R, Cancelled> {
        if let Some(options) = parallel {
            options.check()?;
        }
        Ok(body(item))
    };
    match parallel {
        Some(options) if items.len() >= min_parallel => {
            run_with(options, || items.into_par_iter().map(run).collect())
        }
        _ => items.into_iter().map(run).collect(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::CancellationToken;

    #[test]
    fn a_loop_gives_its_results_in_order_whether_parallel_or_not() {
        let squares: Vec<u64> = (0..1000).map(|i| i * i).collect();
        let options = ParallelOptions::threads(4);
        for parallel in [None, Some(&options)] {
            assert_eq!(
                map((0..1000).collect(), parallel, 16, |i: u64| i * i),
                Ok(squares.clone())
            );
        }
    }

    #[test]
    fn a_cancelled_loop_stops() {
        let token = CancellationToken::new();
        token.cancel();
        let options = ParallelOptions::default().with_cancellation(token);
        assert_eq!(
            map((0..1000).collect(), Some(&options), 16, |i: u64| i),
            Err(Cancelled)
        );
        assert_eq!(
            map((0..3).collect(), Some(&options), 16, |i: u64| i),
            Err(Cancelled),
            "sequential too"
        );
    }

    #[test]
    fn a_thread_limit_holds() {
        let options = ParallelOptions::threads(2);
        let threads = run_with(&options, rayon::current_num_threads);
        assert_eq!(threads, 2);
    }
}
