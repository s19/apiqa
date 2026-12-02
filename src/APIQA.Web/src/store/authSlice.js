import { createAsyncThunk, createSlice } from '@reduxjs/toolkit';
import { authApi } from '../services/apiClient';

export const login = createAsyncThunk('auth/login', async ({ username, password }, { rejectWithValue }) => {
  try {
    const { data } = await authApi.login(username, password);
    localStorage.setItem('token', data.token);
    localStorage.setItem('role', data.role);
    localStorage.setItem('displayName', data.displayName || data.username || '');
    localStorage.setItem('username', data.username || '');
    return data;
  } catch (e) {
    return rejectWithValue(e.response?.data?.error || 'Ошибка входа');
  }
});

const slice = createSlice({
  name: 'auth',
  initialState: {
    token: localStorage.getItem('token'),
    role: localStorage.getItem('role') || 'viewer',
    displayName: localStorage.getItem('displayName') || '',
    username: localStorage.getItem('username') || '',
    status: 'idle',
    error: null
  },
  reducers: {
    logout(state) {
      state.token = null;
      state.role = 'viewer';
      state.displayName = '';
      state.username = '';
      localStorage.removeItem('token');
      localStorage.removeItem('role');
      localStorage.removeItem('displayName');
      localStorage.removeItem('username');
    }
  },
  extraReducers: (b) => {
    b.addCase(login.pending, (s) => { s.status = 'loading'; s.error = null; });
    b.addCase(login.fulfilled, (s, a) => {
      s.status = 'succeeded';
      s.token = a.payload.token;
      s.role = a.payload.role;
      s.displayName = a.payload.displayName || a.payload.username || '';
      s.username = a.payload.username || '';
    });
    b.addCase(login.rejected, (s, a) => { s.status = 'failed'; s.error = a.payload; });
  }
});

export const { logout } = slice.actions;
export default slice.reducer;
