import cv2, numpy as np
class Kalman2D:
    """
    Prozessrauschen Q (process noise). Gibt an wie sicher die Schätzung des Modells ist. 
        - großes Q: Schätzungen sind nicht vertrauenswürdig
        - kleines Q: Schätzungen sind vertauenswürdig
    Messrauschen R (sensor noise). Gibt an wie sicher die Messung der Sensoren ist.
        - großes R: Messungen sind nicht vertrauenswürdig -> glatteres Ergebnis, dafür größere Verzögerung
        - kleines R: Messungen sind vertauenswürdig -> schnelle Reaktion auf Änderung, dafür mehr rauschen
    """
    def __init__(self, process_noise = 0.125, sensor_noise = 4.0, initial_x = 0.0, initial_y = 0.0):
        self.kalman = cv2.KalmanFilter(4,2) # 4 Zustände, 2 Dimensionen     
        self.kalman.transitionMatrix = np.float32([[1,0,1,0],[0,1,0,1],[0,0,1,0],[0,0,0,1]])    # state transition matrix (A) 
        self.kalman.measurementMatrix = np.float32([[1,0,0,0],[0,1,0,0]])                       # measurement matrix (H) 
        self.kalman.processNoiseCov = np.eye(4, dtype=np.float32) * process_noise               # process noise covariance matrix (Q) 
        self.kalman.measurementNoiseCov = np.eye(2, dtype=np.float32) * sensor_noise            # measurement noise covariance matrix (R) 
        self.kalman.errorCovPost = np.eye(4, dtype=np.float32)                                  # posteriori error estimate covariance matrix (P(k)): P(k)=(I-K(k)*H)*P'(k) 
        self.kalman.statePost = np.float32([[initial_x], [initial_y], [0], [0]])                # corrected state (x(k)): x(k)=x'(k)+K(k)*(z(k)-H*x'(k)) 

    def get_filtered_value(self, x, y):
        self.kalman.predict()
        state = self.kalman.correct(np.float32([[x],[y]])).flatten()
        return float(state[0]), float(state[1])

    def predict_next(self, frames=1):
        x,y ,vx, vy = self.kalman.statePost.flatten()
        return float(x + vx*frames), float(y + vy*frames)