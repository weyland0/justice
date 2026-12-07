"""Justice T-13 workload for a dedicated local test instance."""

import argparse
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, field
from datetime import datetime, timezone
import hashlib
import http.client
import json
import math
import os
from pathlib import Path
import ssl
import sys
from threading import Event
import time
from urllib.parse import urlsplit
from uuid import UUID, uuid4


PERIOD = "from=2026-11-01&to=2026-12-01"
PROFILE = ("detail", "timer", "detail", "list", "detail",
           "action", "detail", "stats", "list", "detail")


def task_id(employee, number):
    digest = hashlib.md5(f"justice-t13-task:{employee}:{number}".encode(), usedforsecurity=False)
    return str(UUID(digest.hexdigest()))


@dataclass
class Result:
    status: int
    body: bytes
    elapsed: float
    transport_error: str = ""

    def json(self):
        return json.loads(self.body)

    def check(self, expected, label):
        if self.status != expected:
            raise RuntimeError(f"{label}: {self.status}, {self.error_label()}")
        return self.json() if expected == 200 else None

    def error_label(self):
        if self.transport_error:
            return self.transport_error
        try:
            parsed = self.json()
            return str(parsed.get("code", "no_error_code")) if isinstance(parsed, dict) else "no_error_code"
        except (ValueError, UnicodeError):
            return "invalid_error_response"


@dataclass
class Samples:
    delays: Counter = field(default_factory=Counter)
    statuses: Counter = field(default_factory=Counter)
    errors: Counter = field(default_factory=Counter)
    operations: Counter = field(default_factory=Counter)

    def record(self, operation, result):
        self.delays[math.ceil(result.elapsed * 1000)] += 1
        self.statuses[str(result.status)] += 1
        self.operations[operation] += 1
        if result.status != 200:
            self.errors[f"{operation}:{result.status}:{result.error_label()}"] += 1

    def merge(self, other):
        self.delays.update(other.delays)
        self.statuses.update(other.statuses)
        self.errors.update(other.errors)
        self.operations.update(other.operations)

    def percentile(self, percent):
        target = math.ceil(self.delays.total() * percent / 100)
        count = 0
        for milliseconds, observed in sorted(self.delays.items()):
            count += observed
            if count >= target:
                return milliseconds
        return None

    def summary(self):
        return {
            "requests": self.delays.total(),
            "p50_ms": self.percentile(50),
            "p95_ms": self.percentile(95),
            "p99_ms": self.percentile(99),
            "maximum_ms": max(self.delays, default=None),
            "statuses": dict(self.statuses),
            "errors": dict(self.errors),
            "operations": dict(self.operations),
        }


class Employee:
    def __init__(self, number, origin, context, timeout):
        self.number = number
        self.login = f"load-{number:02d}"
        self.origin = origin
        self.context = context
        self.timeout = timeout
        self.connection = None
        self.token = ""
        self.timers = {}
        self.timer_index = 0
        self.pending_timer = None
        self.reports = {}
        self.pending_report = None

    def request(self, method, path, body=None):
        if self.connection is None:
            self.connection = http.client.HTTPSConnection(
                self.origin.hostname, self.origin.port, context=self.context, timeout=self.timeout
            )
        headers = {"Accept": "application/json"}
        if self.token:
            headers["Authorization"] = f"Bearer {self.token}"
        data = None
        if body is not None:
            headers["Content-Type"] = "application/json; charset=utf-8"
            data = json.dumps(body, ensure_ascii=False).encode("utf-8")

        start = time.perf_counter()
        try:
            self.connection.request(method, path, body=data, headers=headers)
            response = self.connection.getresponse()
            return Result(response.status, response.read(), time.perf_counter() - start)
        except (OSError, http.client.HTTPException) as error:
            self.close()
            return Result(0, b"", time.perf_counter() - start, type(error).__name__)

    def close(self):
        if self.connection is not None:
            self.connection.close()
            self.connection = None

    def prepare(self, password):
        session = self.request("POST", "/api/auth/login", {"login": self.login, "password": password})
        self.token = session.check(200, f"login {self.login}")["accessToken"]
        loaded = self.request("GET", "/api/tasks").check(200, f"fixtures {self.login}")
        tasks = {item["id"]: item for item in loaded}
        expected = {task_id(self.number, i) for i in range(1, 201)}
        if tasks.keys() != expected:
            raise RuntimeError(f"{self.login}: a complete T-13 fixture requires 200 known task IDs")

        self.timers = {i: tasks[task_id(self.number, i)]["timer"]["state"] for i in range(1, 9)}
        if any(state not in ("Idle", "Paused", "Running") for state in self.timers.values()):
            raise RuntimeError(f"{self.login}: timer fixtures must be idle, paused or running")
        active = [i for i, state in self.timers.items() if state == "Running"]
        self.timer_index = active[0] - 1 if active else 0
        self.reports = {
            i: tasks[task_id(self.number, i)]["version"]
            for i in range(9, 57)
            if tasks[task_id(self.number, i)]["status"] == "InProgress"
        }
        stats = self.request("GET", f"/api/statistics?{PERIOD}").check(200, f"statistics fixtures {self.login}")
        if stats["taskCount"] != 144 or stats["actualHours"] != 144 or stats["weightedHours"] != 216:
            raise RuntimeError(f"{self.login}: statistics do not match the T-13 synthetic workload")

    def timer(self):
        if self.pending_timer is None:
            number = self.timer_index + 1
            command = {"Idle": "Start", "Paused": "Resume", "Running": "Pause"}[self.timers[number]]
            self.pending_timer = (number, {"action": command, "requestId": str(uuid4())})
        number, body = self.pending_timer
        result = self.request("POST", f"/api/tasks/{task_id(self.number, number)}/timer", body)
        if result.status == 200:
            state = result.json()["timer"]["state"]
            self.timers[number] = state
            self.pending_timer = None
            if state == "Paused":
                self.timer_index = (self.timer_index + 1) % 8
        return result, "timer"

    def action(self, report_numbers, next_report):
        if self.pending_report is None:
            if time.perf_counter() < next_report or not report_numbers:
                return self.timer()
            number = report_numbers[0]
            self.pending_report = (number, {
                "text": "Синтетический результат для испытания Т-13.",
                "link": None, "version": self.reports[number], "requestId": str(uuid4()),
            })
        number, body = self.pending_report
        result = self.request("POST", f"/api/tasks/{task_id(self.number, number)}/reports", body)
        if result.status == 200:
            self.pending_report = None
            self.reports.pop(number)
            if number in report_numbers:
                report_numbers.remove(number)
        return result, "report"

    def phase(self, start, deadline, measured, think_time, stop):
        numbers = range(33, 57) if measured else range(9, 33)
        report_numbers = [number for number in numbers if number in self.reports]
        initial_reports = len(report_numbers)
        regular, statistics = Samples(), Samples()
        index, reads = self.number % len(PROFILE), 0
        while not stop.is_set() and time.perf_counter() < deadline:
            operation = PROFILE[index]
            index = (index + 1) % len(PROFILE)
            if operation == "list":
                result = self.request("GET", "/api/tasks")
            elif operation == "detail":
                number = 57 + (self.number + reads) % 144
                reads += 1
                result = self.request("GET", f"/api/tasks/{task_id(self.number, number)}")
            elif operation == "timer":
                result, operation = self.timer()
            elif operation == "action":
                sent = initial_reports - len(report_numbers)
                due = start + sent * (deadline - start) / max(1, initial_reports)
                result, operation = self.action(report_numbers, due)
            else:
                result = self.request("GET", f"/api/statistics?{PERIOD}")
            (statistics if operation == "stats" else regular).record(operation, result)
            if think_time:
                stop.wait(think_time)
        return regular, statistics

    def shutdown(self):
        try:
            if self.token:
                self.request("POST", "/api/auth/logout")
        finally:
            self.close()


def phase(executor, employees, seconds, measured, think_time):
    regular, statistics = Samples(), Samples()
    start = time.perf_counter()
    start_utc = datetime.now(timezone.utc).isoformat()
    if seconds:
        stop = Event()
        jobs = [executor.submit(employee.phase, start, start + seconds, measured, think_time, stop)
                for employee in employees]
        try:
            for job in jobs:
                employee_regular, employee_statistics = job.result()
                regular.merge(employee_regular)
                statistics.merge(employee_statistics)
        except BaseException:
            stop.set()
            for job in jobs:
                try:
                    job.result()
                except Exception:
                    pass
            raise
    elapsed = time.perf_counter() - start
    operation_counts = regular.operations + statistics.operations
    return {
        "started_at_utc": start_utc,
        "requested_seconds": seconds,
        "elapsed_seconds": round(elapsed, 3),
        "throughput_per_second": round(operation_counts.total() / elapsed, 2),
        "operations": dict(operation_counts),
        "regular": regular.summary(),
        "statistics": statistics.summary(),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--url", default="https://localhost:7147")
    parser.add_argument("--ca-file", type=Path, help="Local development server PEM certificate")
    parser.add_argument("--users", type=int, default=50)
    parser.add_argument("--warmup-seconds", type=float, default=300)
    parser.add_argument("--measure-seconds", type=float, default=900)
    parser.add_argument("--think-ms", type=float, default=0,
                        help="Optional delay between a user's requests, in milliseconds")
    parser.add_argument("--timeout-seconds", type=float, default=15)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    origin = urlsplit(args.url)
    if (origin.scheme != "https" or origin.hostname not in ("localhost", "127.0.0.1", "::1")
            or origin.username or origin.password or origin.path not in ("", "/")
            or origin.query or origin.fragment):
        parser.error("--url must be a local HTTPS origin for the dedicated T-13 test host")
    if not 1 <= args.users <= 50 or args.warmup_seconds < 0 or args.measure_seconds <= 0:
        parser.error("Use 1–50 users, a nonnegative warmup, and a positive measurement duration")
    if args.think_ms < 0 or args.timeout_seconds <= 0:
        parser.error("Think time must be nonnegative and request timeout positive")
    password = os.environ.get("JUSTICE_LOAD_PASSWORD")
    if not password:
        parser.error("Set JUSTICE_LOAD_PASSWORD to the demo password used when seeding e1")

    context = ssl.create_default_context(cafile=args.ca_file)
    employees = [Employee(number, origin, context, args.timeout_seconds)
                 for number in range(1, args.users + 1)]
    with ThreadPoolExecutor(max_workers=args.users) as executor:
        try:
            print(f"Preparing {args.users} employee sessions", file=sys.stderr, flush=True)
            preparations = [executor.submit(employee.prepare, password) for employee in employees]
            for job in preparations:
                job.result()
            print(f"Warmup: {args.warmup_seconds:g} seconds", file=sys.stderr, flush=True)
            warmup = phase(executor, employees, args.warmup_seconds, False, args.think_ms / 1000)
            print(f"Measurement: {args.measure_seconds:g} seconds", file=sys.stderr, flush=True)
            measurement = phase(executor, employees, args.measure_seconds, True, args.think_ms / 1000)
        finally:
            list(executor.map(Employee.shutdown, employees))

    regular, statistics = measurement["regular"], measurement["statistics"]
    checks = {
        "regular_p95_at_most_2000_ms": regular["p95_ms"] is not None and regular["p95_ms"] <= 2000,
        "statistics_p95_at_most_5000_ms": statistics["p95_ms"] is not None and statistics["p95_ms"] <= 5000,
        "zero_unexpected_errors": not (regular["errors"] or statistics["errors"]),
    }
    report = {
        "origin": args.url,
        "employee_sessions": args.users,
        "tasks_verified_per_employee": 200,
        "expected_total_fixture_tasks": 10000,
        "planned_profile_percent": {"task_reads": 70, "timer_and_reports": 20, "statistics": 10},
        "warmup": warmup,
        "measurement": measurement,
        "checks": checks,
    }
    rendered = json.dumps(report, ensure_ascii=False, indent=2)
    print(rendered)
    if args.output:
        args.output.write_text(rendered + "\n", encoding="utf-8")
    return 0 if all(checks.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
