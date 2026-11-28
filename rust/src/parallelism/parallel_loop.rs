//! The loops that run in parallel when the caller asks for it (C#'s `ParallelLoop`).
//!
//! A query with options runs inside [`run_with`], in the options' pool, and every loop it holds
//! runs on that pool, so that loops nested in loops keep the thread limit together. Each loop
//! runs in parallel only when it is given options and has enough items to pay for a parallel
//! start; otherwise it is a plain loop. Either way each item runs exactly once, so a body that
//! computes only its own result gives the sequential answer, and the options' token is checked
//! at each item.

use std::collections::HashMap;
use std::sync::{Arc, Mutex, OnceLock};

use rayon::prelude::*;
use rayon::{ThreadPool, ThreadPoolBuilder};

use super::parallel_options::{Cancelled, ParallelOptions};

/// Below this many items a loop runs sequentially, even when parallel is asked for: a parallel
/// loop costs tens of microseconds to start. For items of several steps' cost, such as arranging
/// one vertex's neighbors: loops of items of 8 steps pay from about 128 of them (docs/RUST-API.md,
/// "Parallelism"). The loops of single steps and of costlier items take their index's thresholds
/// instead (`ParallelThresholds`).
pub(crate) const MIN_PARALLEL_COUNT: usize = 256;

/// Runs `work` where `options` say: in the pool of their thread count, built once per count and
/// kept, so that every loop it holds stays within the limit; or, with no count, in rayon's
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

/// `Err(Cancelled)` once the options' token, if any, is cancelled: the check of the work between
/// the loops.
pub(crate) fn check(parallel: Option<&ParallelOptions>) -> Result<(), Cancelled> {
    match parallel {
        Some(options) => options.check(),
        None => Ok(()),
    }
}

/// Whether a loop of `count` items runs in parallel: when it has options and at least
/// `min_parallel` items.
fn in_parallel(parallel: Option<&ParallelOptions>, count: usize, min_parallel: usize) -> bool {
    parallel.is_some() && count >= min_parallel
}

/// `body` on each of `items`, the results in their order.
pub(crate) fn map<I: Send, R: Send>(
    items: Vec<I>,
    parallel: Option<&ParallelOptions>,
    min_parallel: usize,
    body: impl Fn(I) -> R + Sync + Send,
) -> Result<Vec<R>, Cancelled> {
    let run = |item: I| -> Result<R, Cancelled> {
        check(parallel)?;
        Ok(body(item))
    };
    if in_parallel(parallel, items.len(), min_parallel) {
        return items.into_par_iter().map(run).collect();
    }
    items.into_iter().map(run).collect()
}

/// `body` on each of `items`, the results in their order, with a state of its own per thread made
/// by `init`, such as a neighbor search, which serves one thread. Sequentially, one state serves
/// every item.
pub(crate) fn map_init<I: Copy + Sync, S, R: Send>(
    items: &[I],
    parallel: Option<&ParallelOptions>,
    min_parallel: usize,
    init: impl Fn() -> S + Sync + Send,
    body: impl Fn(&mut S, I) -> R + Sync + Send,
) -> Result<Vec<R>, Cancelled> {
    let run = |state: &mut S, item: &I| -> Result<R, Cancelled> {
        check(parallel)?;
        Ok(body(state, *item))
    };
    if in_parallel(parallel, items.len(), min_parallel) {
        return items.par_iter().map_init(&init, run).collect();
    }
    let mut state = init();
    items.iter().map(|item| run(&mut state, item)).collect()
}

/// Whether `predicate` holds for some of `items`, with a state of its own per thread as in
/// [`map_init`]. It stops at the first item found; in parallel, the other threads stop soon after.
pub(crate) fn any_init<I: Copy + Sync, S>(
    items: &[I],
    parallel: Option<&ParallelOptions>,
    min_parallel: usize,
    init: impl Fn() -> S + Sync + Send,
    predicate: impl Fn(&mut S, I) -> bool + Sync + Send,
) -> Result<bool, Cancelled> {
    let run = |state: &mut S, item: &I| -> Result<bool, Cancelled> {
        check(parallel)?;
        Ok(predicate(state, *item))
    };
    // The first item that holds, or the cancellation: either ends the search.
    let found = if in_parallel(parallel, items.len(), min_parallel) {
        items
            .par_iter()
            .map_init(&init, run)
            .find_any(|outcome| outcome != &Ok(false))
    } else {
        let mut state = init();
        items
            .iter()
            .map(|item| run(&mut state, item))
            .find(|outcome| outcome != &Ok(false))
    };
    found.unwrap_or(Ok(false))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::CancellationToken;

    #[test]
    fn a_loop_gives_its_results_in_order_whether_parallel_or_not() {
        let numbers: Vec<u64> = (0..1000).collect();
        let squares: Vec<u64> = numbers.iter().map(|i| i * i).collect();
        let options = ParallelOptions::threads(4);
        for parallel in [None, Some(&options)] {
            assert_eq!(
                map(numbers.clone(), parallel, 16, |i| i * i),
                Ok(squares.clone())
            );
            assert_eq!(
                map_init(&numbers, parallel, 16, || 0, |_, i| i * i),
                Ok(squares.clone())
            );
            assert_eq!(
                any_init(&numbers, parallel, 16, || (), |(), i| i == 999),
                Ok(true)
            );
            assert_eq!(
                any_init(&numbers, parallel, 16, || (), |(), i| i == 1000),
                Ok(false)
            );
        }
    }

    #[test]
    fn a_cancelled_loop_stops() {
        let token = CancellationToken::new();
        token.cancel();
        let options = ParallelOptions::default().with_cancellation(token);
        let numbers: Vec<u64> = (0..1000).collect();
        assert_eq!(
            map(numbers.clone(), Some(&options), 16, |i| i),
            Err(Cancelled)
        );
        assert_eq!(
            map_init(&numbers[..3], Some(&options), 16, || (), |(), i| i),
            Err(Cancelled),
            "sequential too"
        );
        assert_eq!(
            any_init(&numbers, Some(&options), 16, || (), |(), _| false),
            Err(Cancelled)
        );
    }

    #[test]
    fn a_thread_limit_holds_for_nested_loops() {
        let options = ParallelOptions::threads(2);
        let threads = run_with(&options, || {
            let inner: Vec<usize> = (0..64).collect();
            map(inner, Some(&options), 1, |_| rayon::current_num_threads()).unwrap()
        });
        assert!(threads.iter().all(|&count| count == 2));
    }
}
