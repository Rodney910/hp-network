import { useEffect } from "react";
import { healthCheck } from "./services/api";

function App() {
  useEffect(() => {
    healthCheck().then(console.log);
  }, []);

  return (
    <div className="min-h-screen flex items-center justify-center">
      <h1 className="text-3xl font-bold">
        HP Network Initialized
      </h1>
    </div>
  );
}

export default App;
