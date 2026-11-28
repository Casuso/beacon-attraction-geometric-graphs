//! The timing of the performance report: the median of several calls after a warm-up, measured
//! with a stopwatch, as C#'s report and Python's; and times and counts written as those reports
//! write them, so that the tables of docs/PERFORMANCE.md read alike.

use std::time::{Duration, Instant};

/// The median time of `runs` calls after one call to warm up, and the last call's result. A call of
/// a second or more needs no warm-up, so it counts as the first run, as in Python's report.
pub fn median<R>(runs: usize, mut call: impl FnMut() -> R) -> (Duration, R) {
    let (warm_up, mut result) = timed(&mut call);
    let mut times = Vec::new();
    if warm_up >= Duration::from_secs(1) {
        times.push(warm_up);
    }
    while times.len() < runs {
        let (time, last) = timed(&mut call);
        times.push(time);
        result = last; // the previous result is dropped here, after its timing
    }
    times.sort_unstable();
    (times[times.len() / 2], result)
}

/// The time of one call, and its result.
fn timed<R>(call: &mut impl FnMut() -> R) -> (Duration, R) {
    let start = Instant::now();
    let result = call();
    (start.elapsed(), result)
}

/// A time as C#'s report writes it: `1.6 µs`, `52 µs`, `25.3 ms`, `769 ms`, `1,164.83 s`.
pub fn text(time: Duration) -> String {
    let milliseconds = time.as_secs_f64() * 1e3;
    let microseconds = milliseconds * 1e3;
    if milliseconds < 0.01 {
        return format!("{microseconds:.1} µs");
    }
    if milliseconds < 1.0 {
        return format!("{microseconds:.0} µs");
    }
    if milliseconds < 100.0 {
        return format!("{milliseconds:.1} ms");
    }
    if milliseconds < 1000.0 {
        return format!("{milliseconds:.0} ms");
    }
    let seconds = format!("{:.2}", time.as_secs_f64());
    let (whole, fraction) = seconds.split_once('.').expect("two decimals");
    format!(
        "{}.{fraction} s",
        grouped(whole.parse().expect("whole seconds"))
    )
}

/// A count with its thousands grouped: `1,000,000`.
pub fn grouped(count: usize) -> String {
    let digits = count.to_string();
    let mut text = String::new();
    for (i, digit) in digits.chars().enumerate() {
        if i > 0 && (digits.len() - i).is_multiple_of(3) {
            text.push(',');
        }
        text.push(digit);
    }
    text
}
