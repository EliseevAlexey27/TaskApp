import http from "k6/http";
import { check, sleep } from "k6";
import { Rate, Trend } from "k6/metrics";

const taskListDuration = new Trend("task_list_duration", true);
const taskListErrors = new Rate("task_list_errors");

export const options = {
  vus: 10,
  duration: "30s",
  thresholds: {
    task_list_duration: ["p(95)<200"],
    task_list_errors: ["rate<0.01"],
  },
};

const baseUrl = __ENV.BASE_URL;
const workspaceId = __ENV.WORKSPACE_ID;
const accessToken = __ENV.ACCESS_TOKEN;

if (!baseUrl || !workspaceId || !accessToken) {
  throw new Error("BASE_URL, WORKSPACE_ID and ACCESS_TOKEN are required.");
}

export default function () {
  const response = http.get(
    `${baseUrl}/api/workspaces/${workspaceId}/tasks?page=1&pageSize=50`,
    {
      headers: { Authorization: `Bearer ${accessToken}` },
      tags: { operation: "task-list" },
    },
  );

  const succeeded = check(response, {
    "task list returns 200": (result) => result.status === 200,
  });
  taskListDuration.add(response.timings.duration);
  taskListErrors.add(!succeeded);
  sleep(0.2);
}
