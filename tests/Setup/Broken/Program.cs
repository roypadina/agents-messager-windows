// Setup must restore 1.0.1 when this executable fails its startup check.
return args is ["--updated-from", ..] ? 1 : 0;
